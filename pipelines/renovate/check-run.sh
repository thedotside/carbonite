#!/usr/bin/env bash
# Fails when Renovate could not do its work. Renovate itself ends with 0: it only warns about a
# refused push, mentions a refused pull request at the debug level alone, and skips a repository
# that it may not open. With a token that cannot write, every run was green and proposed nothing.
#
# Usage: pipelines/renovate/check-run.sh <log file of Renovate: JSON lines, debug level>
set -euo pipefail

log="${1:?usage: pipelines/renovate/check-run.sh <log file>}"
if [[ ! -s "$log" ]]; then
  echo "::error::Renovate left no log in $log, so nothing says whether it did its work. Check RENOVATE_LOG_FILE in pipelines/renovate/action.yml."
  exit 1
fi

# The API names the missing right in a header; a refused push only explains it in its message.
# Refused reads do not count, except the security alerts: Renovate works without the others.
missing="$(jq -sRr '
  [
    split("\n")[] | fromjson? | .err? | select(type == "object")
    | (.message // "" | tostring) as $message
    | if (.response.body? | tostring | contains("Resource not accessible by personal access token")) then
        .response.headers["x-accepted-github-permissions"]
        // (if .options.method? == "GET" then "unknown right=read" else "unknown right=write" end)
      elif ($message | test("refusing to allow .* workflow")) then "workflows=write"
      elif ($message | test("Permission to .* denied to|Write access to repository not granted")) then "contents=write"
      else empty end
    | select(test("=write|alerts"))
  ]
  | group_by(.) | map("\(.[0]) (\(length))") | join(", ")
' "$log")"

if [[ -n "$missing" ]]; then
  echo "::error title=GitHub refused what Renovate tried to do::The RENOVATE_TOKEN token lacks these rights on $GITHUB_REPOSITORY (number of refusals): $missing. Its owner must give it access to this repository with the rights listed in docs/developpement.md, section Renovate."
  exit 1
fi

# Any other result means that Renovate gave up, for example "forbidden" or "bad-credentials".
result="$(jq -sRr '
  [split("\n")[] | fromjson? | select(.msg? == "Repository finished") | .result] | last // "unknown"
' "$log")"

if [[ "$result" != "done" && "$result" != "automerged" ]]; then
  echo "::error title=Renovate gave up on this repository::It ended with the result \"$result\" instead of \"done\", so it may have proposed nothing. The end of its log, above, says why. After a network failure, run the workflow again."
  exit 1
fi
echo "Renovate did its work, and GitHub refused nothing."
