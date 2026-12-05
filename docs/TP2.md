# TP2 : Entity Framework Core et CRUD

## Ce qui a été fait

| Étape de l'énoncé | Fichier(s) |
|---|---|
| Modèles `Movie`, `Genre`, `Customer` (Id, Name), `<Nullable>enable</Nullable>` | `Models/*.cs`, `TP_Refait.csproj` |
| I.1 Packages NuGet | `TP_Refait.csproj` |
| I.2 Chaîne de connexion | `appsettings.json` (`DefaultConnection`) |
| I.3 `ApplicationDbContext` (dossier `Data`) | `Data/ApplicationDbContext.cs` |
| I.4 Enregistrement du service | `Program.cs` |
| I.5 Migration `InitialCreate` | `Migrations/Catalog/*_InitialCreate.cs` |
| I.6 Seed des genres, migration `SeedGenres` | `ApplicationDbContext.OnModelCreating`, `Migrations/Catalog/*_SeedGenres.cs` |
| II. `MovieController.Index`/`Details` lisent la base | `Controllers/MovieController.cs` |
| II. `GenreController` + vues `Index` (List) et `Create` (Create) | `Controllers/GenreController.cs`, `Views/Genre/*` |
| 1. Relation Genre–Movie, migration `AddGenreToMovie` | `Models/Genre.cs`, `Models/Movie.cs` |
| 2. CRUD complet de Movie (Index avec genre, Create, Edit, Delete) | `MovieController`, `Views/Movie/{Index,Create,Edit,Delete,Details}.cshtml` |
| 3. Tri (`sortOrder`) et pagination (`page`, `pageSize`, 5 par défaut) | `MovieController.Index`, `Views/Movie/Index.cshtml` |
| Avancé 1 : `IsAvailable` (migration `AddIsAvailableToMovie`) | `Models/Movie.cs` |
| Avancé 1 : `RentalDbContext` (Customer, Rental), base séparée, migration `InitialRental` | `Data/RentalDbContext.cs`, `Models/Rental.cs`, `Migrations/Rental/*` |
| Avancé 2 : connexion MongoDB | `Program.cs` (`IMongoClient`, `IMongoDatabase`), `appsettings.json` (`MongoDb`) |

## Migrations créées

| Contexte | Dossier | Migrations (dans l'ordre) |
|---|---|---|
| `ApplicationDbContext` | `Migrations/Catalog` | `InitialCreate`, `SeedGenres`, `AddGenreToMovie`, `AddIsAvailableToMovie` |
| `RentalDbContext` | `Migrations/Rental` | `InitialRental` |

L'énoncé ne nomme pas les deux dernières : j'ai choisi `AddIsAvailableToMovie` et `InitialRental`.

### Correction faite dans une migration générée

**`AddIsAvailableToMovie`** : EF a généré `AddColumn<bool>("IsAvailable", ..., defaultValue: false)`. La valeur
C# `= true` du modèle n'est pas une valeur par défaut SQL, donc EF prend la valeur par défaut du type (`false`).
Conséquence : tous les films **déjà en base** seraient devenus « non disponibles ». J'ai remplacé la valeur par
`defaultValue: true`, avec un commentaire `CORRECTION MANUELLE` dans le fichier. Le snapshot du modèle ne change
pas, et `dotnet ef migrations add` sur le modèle actuel ne détecte aucune différence.

## Réponses aux questions et observations

### Code First et migrations
`dotnet ef migrations add` compare le modèle C# au snapshot (`*ModelSnapshot.cs`) et génère le code C# de la
différence ; `dotnet ef database update` exécute les migrations manquantes et les enregistre dans la table
`__EFMigrationsHistory`. Le seed `HasData` produit des `InsertData` dans la migration (`SeedGenres`).

### Ce qu'EF Core envoie réellement à la base (journal `Microsoft.EntityFrameworkCore.Database.Command`)

`Index` (tri + pagination + `Include(m => m.Genre)`) :

```sql
SELECT COUNT(*) FROM "Movies" AS "m";

SELECT "m0"."Id", "m0"."GenreId", "m0"."IsAvailable", "m0"."Name", "g"."Id", "g"."Name"
FROM (
    SELECT "m"."Id", "m"."GenreId", "m"."IsAvailable", "m"."Name"
    FROM "Movies" AS "m"
    ORDER BY "m"."Name" DESC, "m"."Id"
    LIMIT @p1 OFFSET @p
) AS "m0"
INNER JOIN "Genres" AS "g" ON "m0"."GenreId" = "g"."Id"
ORDER BY "m0"."Name" DESC, "m0"."Id"
```

- `Include` devient un `INNER JOIN` (la clé étrangère est obligatoire). Sans `Include`, `Genre` resterait `null`.
- Le tri et la pagination (`OrderBy`, `Skip`, `Take`) sont faits **par la base** (`ORDER BY`, `LIMIT/OFFSET`), pas
  en mémoire.
- `Create` → `INSERT INTO "Movies" ("GenreId", "IsAvailable", "Name") VALUES (...) RETURNING "Id";`
- `Edit` → `UPDATE` des seules colonnes modifiées (suivi des modifications) ; `Delete` → `DELETE ... WHERE "Id" = @p`.

### Sécurité
- `[ValidateAntiForgeryToken]` sur tous les POST. Le Tag Helper `<form asp-action>` insère le jeton. Vérifié par
  les tests : un POST sans jeton renvoie **400**.
- `[Bind("Name")]` et `[Bind("Name,GenreId")]` limitent les champs acceptés (protection contre le sur-postage).

### `Edit` et `IsAvailable`
Le POST `Edit` ne fait **pas** `_db.Update(movie)` : `IsAvailable` n'est pas dans le formulaire et vaudrait donc
`true` (valeur par défaut), ce qui remettrait un film loué en « disponible ». L'action recharge l'entité et ne
modifie que `Name` et `GenreId`. Un test le vérifie.

### Deux DbContext
- `ApplicationDbContext` → `CinemaDb.db` (`DefaultConnection`), `RentalDbContext` → `RentalDb.db` (`DefaultConnection2`).
- Dès qu'il y a deux contextes, `dotnet ef` exige `--context`. Sans cette option, l'outil répond :
  `More than one DbContext was found. Specify which one to use.` (vérifié).
- Chaque contexte a son propre historique (`__EFMigrationsHistory` dans chaque base) et son propre snapshot.
- `Rental.MovieId` est une référence **logique** : le film est dans une autre base, donc pas de clé étrangère et
  pas de `JOIN` possible entre les deux bases.

### MongoDB : quels changements ?
La connexion est enregistrée dans `Program.cs` : un `IMongoClient` (Singleton, thread-safe) et un
`IMongoDatabase` (`CinemaReviews`). La lecture et l'écriture des avis sont faites au TP3.

| Aspect | EF Core + SQL | MongoDB |
|---|---|---|
| Schéma | Fixé par les classes et les migrations : tables, colonnes typées, contraintes. | Pas de schéma imposé : chaque document d'une collection peut avoir des champs différents (avis avec ou sans `spoiler`, `language`...). La collection est créée au premier insert. |
| Migrations | `dotnet ef migrations add` / `database update`, historique dans `__EFMigrationsHistory`. | Aucun outil de migration : pas de `DbContext`, pas de snapshot. Une évolution de structure se gère dans le code (champs optionnels) ou avec des scripts. |
| Relations | Clés étrangères, `Include` → `JOIN`, intégrité garantie par la base. | Pas de clé étrangère ni de jointure côté ORM : on stocke une référence logique (`MovieId`) ou on imbrique les données. L'intégrité est à la charge de l'application. |
| Transactions | `SaveChanges` est transactionnel dans **une** base ; deux contextes, c'est deux transactions séparées. | Une écriture est atomique **par document**. Les transactions multi-documents existent mais demandent un replica set. Aucune transaction ne couvre à la fois SQL et MongoDB. |
| Accès aux données | LINQ traduit en SQL par EF, suivi des modifications (`SaveChanges`). | Pilote `MongoDB.Driver` : `Find`, `InsertOne`, `Aggregate`... sans suivi des modifications ; chaque appel part directement au serveur. |
| Identifiants | `int` auto-incrémenté (ou `Guid`). | `_id` de type `ObjectId`, généré par le client. |
| Outillage | `dotnet ef`, explorateur SQL, DB Browser for SQLite. | `mongosh`, MongoDB Compass ; pas de génération de code. |

## Écarts avec l'énoncé et choix faits

- **SQLite au lieu de SQL Server** (consigne du projet) : packages `Microsoft.EntityFrameworkCore`, `.Design`,
  `.Sqlite` et `.Tools` (au lieu de `.SqlServer`), `UseSqlite(...)` au lieu de `UseSqlServer(...)`, et chaînes
  `Data Source=CinemaDb.db` / `Data Source=RentalDb.db`.
- **`--context` et `--output-dir` dès la première migration** (consigne du projet) : les migrations du catalogue
  sont dans `Migrations/Catalog` dès `InitialCreate`, celles de la location dans `Migrations/Rental`.
- **Schéma `rental`** : le code de l'énoncé (`HasDefaultSchema("rental")`) est conservé, mais SQLite ne gère pas
  les schémas. EF l'indique (« SQLite does not support schemas. This configuration will be ignored ») et crée les
  tables `Customers` et `Rentals` sans schéma.
- **Avertissement SQLite sur `AddGenreToMovie`** : ajouter une clé étrangère oblige EF à reconstruire la table
  `Movies`. Cette reconstruction (`PRAGMA foreign_keys`) ne peut pas s'exécuter dans une transaction, d'où
  l'avertissement « cannot be executed in a transaction ». La migration s'applique correctement sur une base vide.
- **Vues « scaffoldées »** : l'outil `dotnet-aspnet-codegenerator` n'est pas installé ; les vues ont été écrites
  au format exact du scaffolding (List, Create, Edit, Delete). Dans `Views/Genre/Index.cshtml`, les liens
  Edit/Details/Delete du modèle List sont retirés, car `GenreController` n'a que `Index` et `Create`.
- **CRUD de Genre** : l'énoncé ne demande que `Index` et `Create` pour `GenreController` ; rien de plus n'a été
  ajouté. Les tests couvrent donc la liste et la création (valide, invalide, sans jeton).
- **Route `/Movie`** : `Index` a deux routes par attribut (TP1-Q4). `Order = 0` sur `[Route("Movie")]` fait de
  `/Movie` l'URL utilisée pour générer les liens et les redirections. Sans cela, le framework produisait `/Movie/Index`.
- **Tri** : liens de tri sur les colonnes Nom et Genre (un 2e clic inverse l'ordre). Un tri secondaire par `Id`
  ou par `Name` garde l'ordre stable d'une page à l'autre. Une page hors limites est ramenée à la dernière page.
- **`MovieCustomers` (TP1-Q5)** : le film est maintenant lu dans la base ; les clients restent la liste statique
  du TP1.
- **Tests du TP1 adaptés** : les films viennent maintenant de la base, donc la fixture du TP1 y insère les quatre
  films de la maquette. Le test de `/Movie/Edit/1` vérifie le formulaire d'édition (le `Content("Test Id1")` du
  TP1 a été remplacé par le vrai `Edit` du TP2). L'en-tête « Nom » est vérifié comme lien de tri.

## Commandes lancées

```bash
cd TP_Refait
dotnet add package Microsoft.EntityFrameworkCore        --version 10.0.13
dotnet add package Microsoft.EntityFrameworkCore.Design --version 10.0.13
dotnet add package Microsoft.EntityFrameworkCore.Sqlite --version 10.0.13
dotnet add package Microsoft.EntityFrameworkCore.Tools  --version 10.0.13
dotnet add package MongoDB.Driver

dotnet ef migrations add InitialCreate         --context ApplicationDbContext --output-dir Migrations/Catalog
dotnet ef migrations add SeedGenres            --context ApplicationDbContext --output-dir Migrations/Catalog
dotnet ef migrations add AddGenreToMovie       --context ApplicationDbContext --output-dir Migrations/Catalog
dotnet ef migrations add AddIsAvailableToMovie --context ApplicationDbContext --output-dir Migrations/Catalog
dotnet ef migrations add InitialRental         --context RentalDbContext      --output-dir Migrations/Rental

# vérification sur des bases vides
rm -f CinemaDb.db* RentalDb.db*
dotnet ef migrations list    --context ApplicationDbContext
dotnet ef database update    --context ApplicationDbContext
dotnet ef migrations list    --context RentalDbContext
dotnet ef database update    --context RentalDbContext

dotnet build
dotnet test
dotnet run --no-launch-profile --urls http://localhost:5199   # puis curl
```

## Résultats des tests

- `dotnet build` : **0 avertissement, 0 erreur**.
- `dotnet ef migrations list` puis `database update` sur des bases vides : 4 migrations appliquées pour le catalogue,
  1 pour la location, 0 en attente ensuite.
- `dotnet test` : **33 réussis, 0 échec** (15 TP1 + 12 `TP2CrudTests` + 6 `TP2SortPagingTests`).
  Chaque classe de tests a ses propres bases SQLite temporaires, créées avec les **vraies migrations**
  (`Database.Migrate()`).
  - Genre : liste du seed, création valide (302 → `/Genre`), création invalide (« The Name field is required. »),
    POST sans jeton → 400.
  - Movie : liste des genres dans Create, création valide (genre affiché **par son nom**, `IsAvailable = true`),
    création invalide (formulaire réaffiché, genre resélectionné), POST sans jeton → 400, Details lu en base, Edit
    (nom + genre modifiés, `IsAvailable` **non** remis à `true`), Edit inexistant → 404, Delete (confirmation puis
    suppression).
  - Tri et pagination : tri par défaut (nom), `name_desc`, `genre`, `genre_desc`, `page`/`pageSize`, page hors
    limites, tri + pagination combinés, liens de tri et précédent/suivant.
- `dotnet run` + curl (après création d'un genre et de 6 films par formulaire avec jeton) :

  ```
  POST /Genre/Create             302 -> /Genre
  /Movie                         200
  /Movie?sortOrder=name_desc     200
  /Movie?page=2                  200   (6e film : The Matrix)
  /Movie/Details/1               200
  /Movie/Edit/1                  200
  /Movie/Delete/1                200
  /Movie/Create                  200
  /Genre                         200
  /Genre/Create                  200
  /Movie/released/2020/03        200
  /Movie/CustomerDetails/2       200
  ```
