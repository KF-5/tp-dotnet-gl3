# TP3 : relations, seed data, deux DbContext et MongoDB

> **État : terminé, 55/55 tests réussis.** Lors d'une première passe, MongoDB n'était pas installé et les
> 9 tests qui passent par MongoDB échouaient (délai de sélection du serveur). MongoDB a ensuite été installé
> (`winget install MongoDB.Server`, service sur `localhost:27017`), et tous les tests passent, sans aucune
> modification du code ni des tests. Voir [« Résultats avec MongoDB »](#résultats-avec-mongodb).

## Ce qui a été fait

| Étape de l'énoncé | Fichier(s) |
|---|---|
| 1. `Customer` hors du catalogue ; migration `CatalogV2` | `Data/ApplicationDbContext.cs` |
| 1. `MembershipType`, `Customer`, `Rental` dans `RentalDbContext` ; migration `AddMembershipType` | `Models/*.cs`, `Data/RentalDbContext.cs` |
| 2. `CustomerController.Index` : Include **et** Select vers un ViewModel, SQL affiché | `Controllers/CustomerController.cs`, `ViewModels/CustomerListViewModel.cs`, `Views/Customer/Index.cshtml`, `IndexSelect.cshtml` |
| 2. Ajout d'un client + liste `ViewBag.Errors` | `CustomerController.Create`, `Views/Customer/Create.cshtml` |
| 3.1 `Data/Seed/genres.json` + copie dans `bin/` | `Data/Seed/genres.json`, `TP_Refait.csproj` |
| 3.2 Seed du catalogue (genres en Guid, 3 films) ; migration `SeedCatalog` | `ApplicationDbContext.OnModelCreating` |
| 3.3 Seed de la location ; migration `SeedRental` | `RentalDbContext.OnModelCreating` |
| 4.1 `MovieController.Create` : validation en français, `IsAvailable = true`, liste des genres ; migration `MovieValidation` | `Models/Movie.cs`, `MovieController.Create` |
| 4.1 Location : `RentalService` (deux bases), action `Rent`, bouton « Louer » | `Services/RentalService.cs`, `MovieController.Rent`, `Views/Movie/Details.cshtml` |
| 5. Avis MongoDB : lire, insérer, moyenne ; `MovieDetailsViewModel` ; formulaire « Donner un avis » | `Models/Review.cs`, `Services/ReviewService.cs`, `ViewModels/MovieDetailsViewModel.cs`, `MovieController.Details`/`AddReview` |

## Migrations créées

| Contexte | Dossier | Migrations du TP3 | Toutes les migrations |
|---|---|---|---|
| `ApplicationDbContext` | `Migrations/Catalog` | `CatalogV2`, `SeedCatalog`, `MovieValidation` | `InitialCreate`, `SeedGenres`, `AddGenreToMovie`, `AddIsAvailableToMovie`, `CatalogV2`, `SeedCatalog`, `MovieValidation` |
| `RentalDbContext` | `Migrations/Rental` | `AddMembershipType`, `SeedRental` | `InitialRental`, `AddMembershipType`, `SeedRental` |

- **`CatalogV2`** : `Customer` n'a jamais été déclaré dans `ApplicationDbContext` (dès le TP2, il est dans
  `RentalDbContext`), donc il n'y avait rien à supprimer. Pour cette étape, la relation Genre–Movie est configurée
  en **API Fluent** avec `DeleteBehavior.Restrict`, ce que demandent les objectifs du TP3 et ce que suppose le §3.2
  (« à ajouter après la configuration de la relation »). La migration remplace la clé étrangère `Cascade` par
  `Restrict`.
- **`AddMembershipType`** : l'énoncé ne donne pas de nom. Elle crée `MembershipTypes`, ajoute `Email` et
  `MembershipTypeId` à `Customers`, et les clés étrangères (`Restrict`).
- **`MovieValidation`** : l'énoncé ne donne pas de nom. Son `Up()`/`Down()` est **vide** (généré ainsi), mais le
  snapshot change : `HasMaxLength(100)` sur `Name` et `IsConcurrencyToken()` sur `IsAvailable`. Sur SQLite, une
  longueur maximale ne change pas le type `TEXT`, et un jeton de concurrence ne produit aucun DDL (il agit sur les
  `UPDATE` générés). Sur SQL Server, on aurait eu `AlterColumn` → `nvarchar(100)`. Je l'ai gardée pour que le
  snapshot suive le modèle (`has-pending-model-changes` → aucune différence).

### Correction faite dans une migration générée : `SeedCatalog`

Migration **générée** par EF :

```
DeleteData(Genres 1, 2, 3)
AlterColumn<Guid>(Movies.GenreId, ancien type int)
AlterColumn<Guid>(Genres.Id, ancien type int)
InsertData(Genres : 3 Guid)  +  InsertData(Movies : Inception, Gladiator, Interstellar)
```

Résultat sur une base vide, **reproduit** avant correction :

```
dotnet ef database update --context ApplicationDbContext
...
System.InvalidCastException: Unable to cast object of type 'System.Int32' to type 'System.Guid'.
```

**Cause** : SQLite ne sait pas changer le type d'une colonne. EF fait donc `AlterColumn` par **reconstruction de
table** (nouvelle table, copie des lignes, suppression de l'ancienne), et place ces reconstructions **après** les
`InsertData`. Les Guid sont donc d'abord insérés dans les anciennes colonnes `INTEGER`, puis recopiés. La
version 1 du projet obtenait aussi « SQLite Error 20: datatype mismatch ».

**Correction** (commentée dans le fichier) :
- `Up()` : `DropTable(Movies)`, `DropTable(Genres)`, `CreateTable(Genres)` avec `Id` en Guid,
  `CreateTable(Movies)` avec `GenreId` en Guid et la clé étrangère `Restrict`, `CreateIndex(IX_Movies_GenreId)`,
  puis les deux `InsertData`.
- `Down()` : même principe dans l'autre sens, avec les tables telles qu'elles étaient après `CatalogV2` (Id `int`)
  et le seed du TP2 (`SeedGenres`).
- Conséquence : les genres et films saisis **avant** cette migration sont perdus, car un Id `int` ne peut pas
  devenir un Guid stable. C'est sans effet sur une base créée à partir de zéro.
- Vérifié : `database update` (OK), `database update CatalogV2` (Down OK), `database update` de nouveau (OK),
  `has-pending-model-changes` → « No changes have been made to the model since the last migration ».

Rappel du TP2 : `AddIsAvailableToMovie` a aussi été corrigée (`defaultValue: true`, voir `docs/TP2.md`).

## Réponses aux questions

### 2. Include ou Select : SQL généré (`ToQueryString()`, affiché en bas de `/Customer` et `/Customer/IndexSelect`)

**Include** :
```sql
SELECT "c"."Id", "c"."Email", "c"."MembershipTypeId", "c"."Name", "m"."Id", "m"."DiscountPercent", "m"."Name"
FROM "Customers" AS "c"
INNER JOIN "MembershipTypes" AS "m" ON "c"."MembershipTypeId" = "m"."Id"
ORDER BY "c"."Name"
```

**Select vers `CustomerListViewModel`** :
```sql
SELECT "c"."Name", "c"."Email", "m"."Name" AS "MembershipName", "m"."DiscountPercent"
FROM "Customers" AS "c"
INNER JOIN "MembershipTypes" AS "m" ON "c"."MembershipTypeId" = "m"."Id"
ORDER BY "c"."Name"
```

**Ce qu'on remarque** :
- Les deux requêtes font **la même jointure** (`INNER JOIN`, car `MembershipTypeId` est obligatoire) et le même
  tri, en **une seule requête**.
- `Include` charge **toutes les colonnes** des deux tables (clés comprises) pour construire des entités
  complètes. `Select` ne lit que les **4 colonnes affichées** : moins de données transférées, et la vue reçoit un
  objet fait pour elle.
- Avec `Select`, `Include` est inutile : la navigation `c.MembershipType.Name` dans la projection suffit à
  produire la jointure.

**Effet de `AsNoTracking()`** : les entités lues ne sont **pas suivies** par le `DbContext` (pas de copie
d'origine ni d'enregistrement dans le change tracker). La lecture est plus rapide et consomme moins de mémoire,
mais modifier ces objets puis appeler `SaveChanges()` n'enverrait rien à la base. C'est le bon choix pour une page
en lecture seule. La requête SQL est **identique** avec ou sans `AsNoTracking()` : seul le traitement côté .NET
change. Avec un `Select` vers un ViewModel (qui n'est pas une entité), rien n'est suivi de toute façon.

### 2. `ViewBag.Errors` : que produit ce code ?

`ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)` rassemble **toutes** les erreurs du
`ModelState` dans une seule liste, quel que soit le champ concerné. La vue les affiche en liste rouge en haut du
formulaire. On y trouve deux sortes d'erreurs :
- **validation** (attributs) : `The Name field is required.` (`[Required]`),
  `The Email field is not a valid e-mail address.` (`[EmailAddress]`) ;
- **liaison** (conversion impossible) : `The value 'abc' is not valid for MembershipTypeId.` (texte envoyé
  dans un champ `int`).

C'est l'équivalent d'un `asp-validation-summary="All"` écrit à la main. Les messages restent aussi affichés à
côté de chaque champ par `asp-validation-for`. Les trois cas sont vérifiés par les tests.

### 3. Seed data
- `HasData` exige des clés explicites : les films ont `Id = 1, 2, 3`, les types d'abonnement et les clients ont
  aussi leurs Id.
- Les données sont **figées dans la migration** : remplacer le seed `int` du TP2 par `genres.json` a produit des
  `DeleteData` (anciens genres) et des `InsertData` (nouveaux), pas une relecture.
- On ne renseigne que la clé étrangère (`GenreId = scienceFiction`), jamais `Genre`.
- Les Guid viennent du fichier JSON (identifiants stables). Un `Guid.NewGuid()` dans `OnModelCreating`
  changerait le modèle à chaque exécution, et chaque `migrations add` produirait un `DeleteData`/`InsertData`.
- Chaque contexte seed ses propres tables : clients et types d'abonnement dans `RentalDbContext`, genres et films
  dans `ApplicationDbContext`.
- `genres.json` est lu depuis `AppContext.BaseDirectory` : sans `CopyToOutputDirectory` dans le `.csproj`,
  `dotnet ef` et l'application ne trouvent pas le fichier.

### Relations et `DeleteBehavior`
| Relation | Configuration | `DeleteBehavior` | Pourquoi |
|---|---|---|---|
| Genre 1–N Movie | API Fluent (`ApplicationDbContext`) | `Restrict` | Supprimer un genre ne doit pas supprimer ses films (avec `Cascade`, c'était le cas). |
| MembershipType 1–N Customer | API Fluent (`RentalDbContext`) | `Restrict` | Un type d'abonnement utilisé ne doit pas disparaître avec ses clients. |
| Customer 1–N Rental | API Fluent (`RentalDbContext`) | `Restrict` | On garde l'historique des locations. |
| Rental → Movie | **aucune** (référence logique `MovieId`) | n/a | Le film est dans une autre base : pas de clé étrangère possible. |

### 4.1 Location sur deux bases : pourquoi ce n'est plus atomique, et comment le sécuriser
`RentalService.RentAsync` modifie `Movie.IsAvailable` (CinemaDb.db) puis ajoute une ligne `Rental`
(RentalDb.db). Deux `DbContext` utilisent deux connexions et donc **deux transactions** : si la 2e écriture
échoue, la 1re est déjà validée. Il n'y a pas de transaction commune. Mesures prises :
1. **Vérifications applicatives** : le client existe (pas de clé étrangère entre les bases), le film existe et
   est disponible (sinon « Ce film est déjà loué. »).
2. **Concurrence optimiste** : `[ConcurrencyCheck]` sur `IsAvailable`. L'`UPDATE` envoyé est
   `UPDATE "Movies" SET "IsAvailable" = @p0 WHERE "Id" = @p1 AND "IsAvailable" = @p2` (relevé dans le journal).
   Si quelqu'un a loué le film entre la lecture et l'écriture, 0 ligne est modifiée →
   `DbUpdateConcurrencyException` → « Ce film vient d'être loué par quelqu'un d'autre. »
3. **Compensation** : si l'insertion de la location échoue, on remet `IsAvailable = true` dans le catalogue.

L'action `Rent` est en POST avec `[ValidateAntiForgeryToken]`. Le bouton « Louer » (avec le choix du client)
n'apparaît que si `IsAvailable` est vrai, et le message d'erreur du service est affiché sur Details (via `TempData`).

### 5. MongoDB : ce qui change
- **Schéma** : aucun schéma imposé. Les champs optionnels vides (`Comment`, `Tags`, `Spoiler`, `Language`) sont
  `null` et `[BsonIgnoreIfNull]` : ils sont **absents** du document. Un avis minimal ne contient que
  `_id, MovieId, Rating, CreatedAt`. La collection `reviews` est créée au premier insert.
- **Relations** : `MovieId` est une référence logique vers la base SQL. Pas de jointure ni de clé étrangère :
  `Details` fait une requête SQL (film), puis deux requêtes MongoDB (avis et moyenne).
- **Requêtes** : `Find(r => r.MovieId == id)` pour les avis, et un pipeline d'agrégation
  `$match` + `$group` (`$avg`) pour que la **moyenne soit calculée par MongoDB**.
- **Transactions** : chaque `InsertOne` est atomique sur son document ; aucune transaction ne couvre à la fois
  SQL et MongoDB.
- **Migrations / outillage** : pas de `DbContext`, pas de `dotnet ef`, pas de snapshot. Le service
  `ReviewService` utilise directement le pilote. Les outils sont `mongosh` et Compass.
- **Durée de vie des services** : `ReviewService` est Singleton (`IMongoClient` est thread-safe), alors que
  `RentalService` est Scoped (il dépend de deux `DbContext`, eux-mêmes Scoped).

### Bug de la version 1 (avis invisibles sur `/Movie/Details/{id}`)
La version 1 a été lue sans être modifiée ; je n'y ai pas trouvé de cause certaine. Dans cette version, le
problème **n'existe pas** (vérifié avec MongoDB, par les tests et avec curl) :
- le formulaire poste sur `/Movie/AddReview/{id}` (`asp-route-id`), donc l'avis est enregistré pour le bon film,
  puis on est redirigé vers `/Movie/Details/{id}` du même film ;
- `Details` relit les avis et la moyenne à chaque affichage (aucun cache) ;
- le test `Avis_insere_affiche_sur_Details_avec_moyenne` vérifie précisément ce parcours (POST du formulaire avec
  jeton → redirection → avis et moyenne visibles sur Details). **Il passe.**

## Écarts avec l'énoncé et choix faits

- **SQLite** au lieu de SQL Server (consigne du projet) ; schéma `rental` ignoré par SQLite (voir TP2).
- **`var Science-fiction`** ne compile pas (un identifiant C# ne peut pas contenir `-`) : remplacé par
  `scienceFiction`.
- **Ordre du seed des films** : le texte extrait du PDF est mélangé, mais la capture du PDF montre Inception →
  Science-fiction, Gladiator → Action, Interstellar → Science-fiction. C'est ce qui a été fait.
- **Formulaire de création de client** : la capture de l'énoncé montre Nom et Type d'abonnement. J'ai ajouté le
  champ **Email**, qui fait partie du modèle et de la liste à afficher (sinon un client créé n'aurait jamais
  d'email). Les messages de `Customer` restent ceux par défaut (anglais), car l'énoncé ne demande le français
  que pour `Movie`.
- **Deux méthodes pour la liste des clients** : `Index` (Include) et `IndexSelect` (Select), avec un lien de
  l'une vers l'autre. Le SQL est affiché dans la page (`<pre>`).
- **`AddReview`** : action POST (avec jeton) qui reçoit `rating` (1 à 5, sinon message d'erreur), `comment`,
  `tags` (séparés par des virgules), `spoiler`, `language`. Si le film n'existe pas : 404.
- **Concurrence optimiste et compensation** : demandées dans les objectifs du TP3, sans étape dédiée ; elles sont
  dans `RentalService`.
- **Tests du TP1 et du TP2 adaptés au seed du TP3** : identifiants de genre en Guid, « Science-fiction » au lieu de
  « Comédie », et les trois films du seed sont retirés de la fixture de tri et pagination pour garder un jeu de
  données fixe.

## Commandes lancées

```bash
cd TP_Refait
dotnet ef migrations add CatalogV2         --context ApplicationDbContext --output-dir Migrations/Catalog
dotnet ef migrations add AddMembershipType --context RentalDbContext      --output-dir Migrations/Rental
dotnet ef migrations add SeedCatalog       --context ApplicationDbContext --output-dir Migrations/Catalog
dotnet ef database update --context ApplicationDbContext      # échec reproduit (Int32 -> Guid), puis correction
dotnet ef database update --context ApplicationDbContext      # OK après correction
dotnet ef database update CatalogV2 --context ApplicationDbContext   # Down OK
dotnet ef migrations add SeedRental        --context RentalDbContext      --output-dir Migrations/Rental
dotnet ef migrations add MovieValidation   --context ApplicationDbContext --output-dir Migrations/Catalog

# vérification sur des bases vides
rm -f CinemaDb.db* RentalDb.db*
dotnet ef migrations list  --context ApplicationDbContext    # 7 migrations
dotnet ef database update  --context ApplicationDbContext
dotnet ef migrations list  --context RentalDbContext         # 3 migrations
dotnet ef database update  --context RentalDbContext
dotnet ef migrations has-pending-model-changes --context ApplicationDbContext   # aucune
dotnet ef migrations has-pending-model-changes --context RentalDbContext        # aucune

dotnet build
dotnet test
dotnet run --no-launch-profile --urls http://localhost:5199   # puis curl
```

Remarque : pendant l'étape 4, deux migrations `MovieValidation` vides et **non commitées** ont été générées par
erreur avant l'enregistrement de `Movie.cs`. Elles ont été retirées avec `dotnet ef migrations remove`, puis la
migration a été régénérée.

## Résultats des tests

### Résultats avec MongoDB

MongoDB installé par `winget install MongoDB.Server` (service Windows, `localhost:27017`).

- `dotnet test` : **55 réussis, 0 échec** (TP1 15, TP2 18, TP3 22), sans aucune modification du code ni des tests.
  Les tests MongoDB utilisent chacun une base `CinemaReviews_Tests_<guid>`, supprimée à la fin.
- `dotnet run` + curl (bases vides migrées) :

  ```
  /Movie/Details/1           200
  POST /Movie/AddReview/1    302 -> /Movie/Details/1   (note 4, commentaire, étiquette)
  POST /Movie/AddReview/1    302                        (note 5, sans champ optionnel)
  /Movie/Details/1           Avis (2), « 5 / 5 », « 4 / 5 », commentaire et étiquette affichés,
                             note moyenne : 4.5 / 5
  POST /Movie/Rent/1         302 ; ensuite le bouton « Louer » n'est plus affiché
  ```

### Première passe, sans MongoDB (historique)

- `dotnet build` : **0 avertissement, 0 erreur**.
- Migrations sur bases vides : 7 appliquées pour le catalogue, 3 pour la location, 0 en attente, aucune
  différence entre le modèle et le snapshot.
- `dotnet test` : **55 tests : 46 réussis, 9 échoués**. Les 9 échecs ont tous la même cause :
  `System.TimeoutException: A timeout occurred after 3008ms selecting a server` (MongoDB absent).

| Classe | Réussis | Échoués (MongoDB absent) |
|---|---|---|
| `TP1Tests` (15) | 14 | `Details_affiche_id_et_nom` |
| `TP2CrudTests` (12) | 11 | `Movie_Details_lit_le_film_en_base` |
| `TP2SortPagingTests` (6) | 6 | – |
| `TP3CustomerTests` (7) | 7 | – |
| `TP3MovieRentalTests` (9) | 8 | `Details_bouton_Louer_seulement_si_disponible_et_message_d_erreur` |
| `TP3ReviewTests` (6) | 0 | les 6 (insertion, affichage sur Details, moyenne, champs absents, note invalide, 404) |

Ce qui est **vérifié** sans MongoDB :
- clients : liste avec Include **et** avec Select (nom, email, type, remise, tri), SQL des deux méthodes
  (colonnes chargées), création valide, création invalide (erreurs `[Required]` et `[EmailAddress]` affichées
  dans la liste `ViewBag.Errors`), erreur de liaison (`abc` dans un champ numérique) ;
- seed du catalogue (3 genres de `genres.json`, 3 films avec le bon genre) ;
- film : messages en français (vide, 1 caractère, 101 caractères), `IsAvailable = true` à la création même si le
  POST envoie `false`, nom du genre (et pas son Guid) dans la liste ;
- location : `IsAvailable` passe à `false`, **une** ligne `Rental` est créée (bon client, date), la **2e location**
  est refusée (toujours une seule ligne), client inconnu refusé (film toujours disponible), POST sans jeton → 400.

`dotnet run` + curl :

```
/                            200
/Movie                       200
/Movie/Create                200
/Genre                       200
/Customer                    200
/Customer/IndexSelect        200
/Customer/Create             200
/Movie/released/2020/03      200
/Movie/CustomerDetails/2     200
/Movie/Edit/1                200
/Movie/Details/1             500 après 30 s   (MongoDB absent : délai de sélection du serveur)
POST /Customer/Create (valide)    302 -> /Customer
POST /Customer/Create (invalide)  200 : <li>The Name field is required.</li>
                                        <li>The Email field is not a valid e-mail address.</li>
POST /Movie/Create (Name=A)       200 : Le nom du film doit contenir entre 2 et 100 caractères.
POST /Movie/Rent/2 (client 1)     302 -> /Movie/Details/2
```

## Publication

Après le passage à 55/55 : `main` avancé sur `tp3-wip` (fast-forward), tag `tp3`, push de `main` et `tp3`.
