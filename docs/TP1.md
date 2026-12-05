# TP1 : ASP.NET Core MVC et systèmes de routage

Projet : `TP_Refait/TP_Refait` (ASP.NET Core MVC, .NET 10). Tests : `TP_Refait/TP_Refait.Tests`.

## Ce qui a été fait

| Étape de l'énoncé | Fichier(s) |
|---|---|
| II. Modèle `Movie (int Id, string? Name)` | `Models/Movie.cs` |
| III. `MovieController` + `Index` | `Controllers/MovieController.cs` |
| IV. Vue Index | `Views/Movie/Index.cshtml` |
| V. Action `Edit(int id)` → `Content("Test Id" + id)` | `MovieController.Edit` |
| Q1 à Q4 : `ByRelease` (conventionnel puis attributs) | `MovieController.ByRelease`, `Program.cs` |
| Q5 : `MovieCustomerViewModel` + vue | `ViewModels/MovieCustomerViewModel.cs`, `MovieController.MovieCustomers`, `Views/Movie/MovieCustomers.cshtml` |
| Q6 : `CustomerDetails(int id)` | `MovieController.CustomerDetails` |
| Q7 : maquettes « Liste des Films » et « Détails du Film » | `Views/Movie/Index.cshtml`, `Views/Movie/Details.cshtml`, `MovieController.Details` |

Les endroits du code qui répondent à une question portent un commentaire `// TP1-Qn`.

## Réponses aux questions

### Q1. Route `Movie/released/2020/03` → `ByRelease(year, month)`

- **Routage conventionnel** (dans `Program.cs`, avant la route `default`) :
  ```csharp
  app.MapControllerRoute(
      name: "movieByRelease",
      pattern: "Movie/released/{year}/{month}",
      defaults: new { controller = "Movie", action = "ByRelease" });
  ```
- **Routage par attribut** (sur l'action) :
  ```csharp
  [Route("Movie/released/{year}/{month}")]
  public IActionResult ByRelease(int year, int month) => Content(...);
  ```

La version conventionnelle est restée dans `Program.cs`, en commentaire : depuis la Q4, l'action porte un attribut
`[Route]`, et une action routée par attribut n'est plus atteignable par une route conventionnelle.

### Q2. `/Movie/released/2020` (sans le mois)

Avec `{year}/{month}`, l'URL `/Movie/released/2020` ne correspond à aucune route : on obtient **404**, car le
segment `month` est obligatoire. Pour rendre le mois optionnel, on ajoute `?` au paramètre de route
(`{month?}`) et on le déclare nullable dans l'action (`int? month`). Sinon, il vaudrait 0 quand il est absent.

### Q3. Contraintes de type

Route finale : `Movie/released/{year:int:length(4)}/{month:int:range(1,12)?}`.

- `/Movie/released/2020/03` → 200 (`ByRelease : year=2020, month=3`)
- `/Movie/released/2020` → 200 (`ByRelease : year=2020`)
- `/Movie/released/20/03` → **404** (year ne fait pas 4 chiffres)
- `/Movie/released/2020/13` → **404** (month hors de 1..12)

Une contrainte non respectée ne produit pas d'erreur 400 : la route **ne correspond pas**, donc on obtient 404.

### Q4. Routage par attributs pour Index, Edit et ByRelease

```csharp
[Route("Movie")] [Route("Movie/Index")]      public IActionResult Index()
[Route("Movie/Edit/{id:int}")]               public IActionResult Edit(int id)
[Route("Movie/released/{year:int:length(4)}/{month:int:range(1,12)?}")] public IActionResult ByRelease(int year, int? month)
```

**Faut-il ajouter `app.MapControllers()` ?** Je l'ai vérifié en lançant les tests dans les trois configurations :

| Configuration de `Program.cs` | Routes par attributs (Index, Edit, ByRelease) | Routes conventionnelles (Details, CustomerDetails, MovieCustomers) |
|---|---|---|
| `MapControllers()` + `MapControllerRoute("default")` | OK | OK |
| `MapControllerRoute("default")` seul | **OK** (15/15 tests verts) | OK |
| `MapControllers()` seul | OK | **404** (5 tests en échec) |

- `MapControllers()` enregistre **uniquement** les actions routées par attributs.
- `MapControllerRoute()` enregistre une route conventionnelle **et** active aussi les routes par attributs : les deux
  passent par la même source d'endpoints des contrôleurs. Dans un projet MVC qui a déjà `MapControllerRoute`,
  `MapControllers()` n'est donc **pas obligatoire**. On la garde pour rendre l'intention explicite. Elle devient
  indispensable dans une API sans route conventionnelle.

**Attributs ou conventionnel ?**

| Critère | Routage par attributs | Routage conventionnel |
|---|---|---|
| Lisibilité | La route est écrite à côté de l'action : on voit tout de suite l'URL. | Les routes sont centralisées dans `Program.cs`, mais il faut les chercher loin du code. |
| Granularité | Très fine : une URL sur mesure par action, plusieurs URL par action, contraintes locales. | Une règle générale pour tous les contrôleurs ; un cas particulier oblige à ajouter une route globale (et à faire attention à l'ordre). |
| Maintenance | Renommer une URL ne touche qu'une action, mais les routes sont dispersées et peuvent entrer en conflit sans qu'on le voie. | Un seul endroit à modifier ; peu de code pour beaucoup d'actions. L'ordre des routes compte et les erreurs sont plus difficiles à repérer. |
| API vs vues | Standard pour les API REST (`[HttpGet("api/...")]`). | Naturel pour les applications MVC avec vues (`{controller}/{action}/{id?}`). |

### Q5. ViewModel `MovieCustomerViewModel`

Action `MovieController.MovieCustomers(int id)` (URL `/Movie/MovieCustomers/1`) ; la vue
`Views/Movie/MovieCustomers.cshtml` déclare `@model MovieCustomerViewModel` et affiche le nom du film puis la liste
des noms de clients.

**Pourquoi pas `@model Movie` et `@model List<Customer>` en même temps ?** Une vue Razor est fortement typée
avec **un seul** type de modèle : la directive `@model` ne peut apparaître qu'une fois, et le contrôleur ne passe
qu'un objet à `View(model)`. Le ViewModel résout ce problème : il **regroupe dans une seule classe toutes les
données dont la vue a besoin** (ici le film et ses clients). La vue reste fortement typée (IntelliSense, erreurs
détectées à la compilation), sans passer par `ViewBag` ou `ViewData` et sans modifier les entités du domaine.

### Q6. `CustomerDetails(int id)`

Recherche dans une liste statique (`Ali`, `Sarra`, `Mehdi`) : `/Movie/CustomerDetails/2` → `Sarra`,
`/Movie/CustomerDetails/99` → `Client introuvable`.

### Q7. Maquettes

- **Liste des Films** (`/Movie`) : tableau centré (60 % de la largeur), colonnes ID / Nom / Image, lignes
  alternées en gris, cellules espacées (16 px), nom cliquable vers les détails, vignette vide à la place de
  l'image (le modèle `Movie` n'a pas de propriété image).
- **Détails du Film** (`/Movie/Details/1`) : cadre « affiche » à gauche, puis à droite une carte où les libellés
  `ID:` et `Nom:` sont alignés sur une grille à deux colonnes.

## Écarts avec l'énoncé et choix faits

- **Nom du projet** : `TP_Refait` (demandé pour ce dossier) au lieu de `ASPCoreFirstApp` ; espace de noms `TP_Refait`.
- **Données de Index** : l'énoncé commence avec `Movie 2`, `Movie 3`, `Movie 4` (vue « Test Vue Index »). La Q7
  demande de reproduire la maquette, qui montre Inception, The Matrix, Interstellar et Blade Runner 2049 (Id 1 à 4).
  Dans l'état final du TP1, la liste statique contient donc les films de la maquette.
- **`Customer`** : l'énoncé du TP1 ne donne pas cette classe ; je l'ai écrite comme `Movie` (`Id`, `string? Name`).
- **`MovieCustomerViewModel`** : les propriétés sont initialisées (`= new()`) pour éviter les avertissements de
  nullabilité CS8618 (`<Nullable>enable</Nullable>` est actif par défaut).
- **Action de la Q5** : l'énoncé ne donne pas de nom ; c'est `MovieCustomers(int id)` dans `MovieController`.
- **Image de la maquette** : simple cadre vide, car `Movie` n'a pas de champ image.

## Commandes lancées

```bash
dotnet new sln -n TP_Refait
dotnet new mvc   -n TP_Refait       -o TP_Refait       --framework net10.0
dotnet new xunit -n TP_Refait.Tests -o TP_Refait.Tests --framework net10.0
dotnet sln add TP_Refait/TP_Refait.csproj TP_Refait.Tests/TP_Refait.Tests.csproj
dotnet add TP_Refait.Tests reference TP_Refait/TP_Refait.csproj
dotnet add TP_Refait.Tests package Microsoft.AspNetCore.Mvc.Testing
dotnet build
dotnet test
dotnet run --no-launch-profile --urls http://localhost:5199   # puis curl
```

## Résultats des tests

- `dotnet build` : **0 avertissement, 0 erreur**.
- `dotnet test` : **15 réussis, 0 échec** (`TP1Tests`).
  - `/Movie` et `/Movie/Index` → 200, tableau de la maquette
  - `/Movie/Edit/1` → `Test Id1`
  - `/Movie/released/2020/03` → 200 ; `/Movie/released/2020` → 200
  - `/Movie/released/20/03`, `/2020/13`, `/2020/00`, `/abcd` → 404
  - `/Movie/CustomerDetails/2` → `Sarra` ; `/99` → `Client introuvable`
  - `/Movie/Details/1` → 200 (ID et Nom) ; `/Movie/Details/999` → 404
  - `/Movie/MovieCustomers/1` → nom du film puis les clients
- `dotnet run` + curl :

  ```
  /                            200
  /Movie                       200
  /Movie/Index                 200
  /Movie/released/2020/03      200  ByRelease : year=2020, month=3
  /Movie/released/2020         200  ByRelease : year=2020
  /Movie/released/20/03        404
  /Movie/released/2020/13      404
  /Movie/CustomerDetails/2     200  Sarra
  /Movie/CustomerDetails/99    200  Client introuvable
  /Movie/Details/1             200
  /Movie/Edit/1                200  Test Id1
  /Movie/MovieCustomers/1      200
  ```
