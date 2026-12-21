# 0003 — Laisser un argument hors du nom

- **Statut :** proposé le 21/12/2026, accepté quand la pull request est fusionnée.
- **Portée :** version `0.2.0`, les deux paquets.
- **Demande :** David (Odonno),
  [thedotside/carbonite#11](https://github.com/thedotside/carbonite/issues/11), « must have ».

## Intention

Avec TUnit, chaque cas d'un test paramétré reçoit un fichier nommé d'après ses arguments. Un argument
qui ne change pas la valeur donne donc plusieurs fichiers identiques, et un argument qui change à
chaque exécution donne un nouveau fichier à chaque fois. Un test doit pouvoir dire : « cet argument
ne compte pas ».

## Décision

- Une option, `SnapshotOptions.IgnoreParameters(params string[])`, et un attribut de paramètre,
  `IgnoreParametersAttribute`. Les deux sont dans le paquet cœur.
- L'adaptateur donne au cœur chaque argument avec le nom de son paramètre. Le cœur retire les
  arguments ignorés avant d'écrire le nom, donc avant de numéroter les marqueurs (`Guid_1`…).
- Une liste vide signifie « tous les paramètres de la méthode ». Les arguments de la classe comptent
  toujours.
- Un nom que le test n'a pas est ignoré sans erreur. Un réglage global s'applique à des tests qui
  n'ont pas ce paramètre, et le mode générique ne connaît jamais les noms.
- Le fichier reçu porte le même nom que la référence, à la différence de Verify : les deux façons
  d'accepter un changement restent vraies.
- Sans adaptateur (xUnit, NUnit, MSTest), l'option et l'attribut compilent et ne changent rien. La
  documentation le dit ; aucun avertissement n'est émis, car un même réglage global peut servir à des
  projets de frameworks différents.

## Ce qui protège du faux vert

Partager un fichier affirme que les cas donnent la même valeur. Le registre de l'exécution le vérifie
déjà : une seconde valeur différente échoue avec `Snapshot conflict`, quel que soit l'ordre des cas.
Le message cite maintenant les arguments ignorés, parce que le conseil habituel (« donnez un nom à
chaque valeur ») n'est pas le bon quand le test a demandé le partage.

## Comment les arguments retrouvent leur paramètre

TUnit donne deux listes, `TestMethodArguments` et `MethodMetadata.Parameters`, qui n'ont pas toujours
la même longueur. Ce tableau a été vérifié à la main avec TUnit 1.40.0, 1.87.0 et 1.95.9, le
21/12/2026. Les tests le vérifient à chaque exécution avec la version du dépôt, et
`eng/package-smoke.sh` vérifie aussi le jeton et le tuple avec 1.40.0 :

| Forme du test | Ce que TUnit donne |
| --- | --- |
| `CancellationToken` injecté | un paramètre, mais aucun argument |
| paramètre qui garde sa valeur par défaut | un paramètre, mais aucun argument |
| tableau `params` | un paramètre, un argument par valeur |
| tuple reçu entier par une source de données | un argument ; avec TUnit 1.40.0, un argument par élément |

`ParameterMetadata.Position` vaut toujours 0 dans le code généré : l'adaptateur suit donc l'ordre des
deux listes, saute le jeton injecté et donne au dernier paramètre les arguments en trop.

## Écarté

- **Une erreur pour un nom inconnu** : impossible en mode générique, et gênant pour un réglage global.
  Le guide conseille `nameof`, ou l'attribut.
- **Un attribut sur la méthode ou sur la classe** : l'attribut de paramètre suit un renommage et se lit
  à l'endroit concerné.
- **Les arguments de la classe, `nom=valeur` dans le nom du fichier, un formateur d'arguments** : aucune
  demande, et chacun ajoute une règle de nommage à apprendre.
- **Supprimer les anciens fichiers par cas** : Carbonite n'efface pas de référence. C'est le sujet de
  [thedotside/carbonite#9](https://github.com/thedotside/carbonite/issues/9).
