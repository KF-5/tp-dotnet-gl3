# TP4 : Architecture en couches, Repository générique et Identity

Dépôt : https://github.com/KF-5/tp-dotnet-gl3 (tag `tp4`).

Rappel des écarts de nommage avec l'énoncé (hérités des TP2 et TP3, voir `docs/TP2.md` et `docs/TP3.md`) :

| Énoncé | Ce projet | Raison |
|---|---|---|
| `CatalogDbContext` | `ApplicationDbContext` (base `CinemaDb.db`) | Nom imposé par le TP2 ; renommer obligerait à régénérer les migrations commitées. |
| `MovieRental/` | `TP_Refait/` | Nom du projet depuis le TP1. |
| `Customer` « dans le catalogue » (II.2) | `Customer` dans `RentalDbContext` (base `RentalDb.db`) | Le TP3 a placé `Customer` dans le contexte de location. |

Arborescence obtenue (I.1) :

```
TP_Refait/
├─ Controllers/    MovieController, GenreController, CustomerController, RentalController, UserManagementController, HomeController
├─ Models/         Movie, Genre, Customer, Rental, MembershipType, Review, ApplicationUser
├─ ViewModels/     … + Tp4ViewModels.cs (PagedResult, MovieListItemVm, GenreCountVm, RentalHistoryItemVm, MostRentedMovieVm)
├─ Data/           ApplicationDbContext, RentalDbContext, AppIdentityDbContext, IdentitySeeder
├─ Repositories/   IGenericRepository<T>, GenericRepository<T>, IMovieRepository, IReviewRepository, UnitOfWork
├─ Services/       IMovieService, IGenreService, ICustomerService, IRentalService, IReviewService, IUserCustomerService
├─ Areas/Identity/ pages Register, Login, Logout générées (scaffolding)
└─ Views/
```

Règle de dépendance : `Controller → Service → Repository → DbContext`. Vérification :

```
$ grep -rn "DbContext\|IMongoDatabase" TP_Refait/Controllers/
(seulement des commentaires)
```

---

# Partie I : services et Repository générique

## I.2 Repository générique

- [Repositories/IGenericRepository.cs](../TP_Refait/Repositories/IGenericRepository.cs) : `GetAllAsync`, `GetByIdAsync`, `FindAsync(Expression<Func<T,bool>>)`, `AddAsync`, `Update`, `Remove`, plus `IQueryable<T> Query()`. L'énoncé l'autorise en I.5 pour que les services composent leurs requêtes.
- [Repositories/GenericRepository.cs](../TP_Refait/Repositories/GenericRepository.cs) : implémentation EF Core (DbContext + `DbSet<T>`).
- `Program.cs` : `builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));` (ligne de l'énoncé, inchangée).

### Q1 : InvalidOperationException à la résolution du repository

**Erreur reproduite.** La première version avait le constructeur `GenericRepository(DbContext context)`. Le test `Q1_repository_qui_demande_DbContext_InvalidOperationException` la reproduit :

```
Unable to resolve service for type 'Microsoft.EntityFrameworkCore.DbContext' while attempting to activate
'...GenericRepository`1[TP_Refait.Models.Movie]'.
```

**Pourquoi.**

1. `AddDbContext<ApplicationDbContext>()` et `AddDbContext<RentalDbContext>()` enregistrent les types **concrets**. Le conteneur de DI ne fait pas de correspondance par héritage : aucun service n'est enregistré sous la classe de base `DbContext`, il ne sait donc pas quoi injecter.
2. Même en enregistrant `DbContext`, il resterait **deux** candidats. Avec deux enregistrements, le conteneur prend le dernier, quel que soit `T`. `GenericRepository<Movie>` pourrait alors recevoir `RentalDbContext` : `Set<Movie>()` lèverait `Cannot create a DbSet for 'Movie' because this type is not included in the model for the context`. Un repository générique ouvert (`GenericRepository<>`) n'a aucun moyen de dire « pour Movie, prends le catalogue ; pour Rental, prends la location ».

**Solution retenue.** Chaque contexte est **aussi** exposé comme `DbContext`, avec la même instance scoped :

```csharp
builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<RentalDbContext>());
```

Le repository reçoit `IEnumerable<DbContext>` et garde le contexte dont le **modèle** contient `T` :

```csharp
var owners = contexts.Where(c => c.Model.FindEntityType(typeof(T)) != null).ToList();
Context = owners.Count switch { 1 => owners[0], 0 => throw …, _ => throw …ambigu };
```

Le test `Q1_corrige_le_repository_generique_choisit_le_bon_contexte` vérifie que `IGenericRepository<Genre>` lit CinemaDb et que `IGenericRepository<Customer>` lit RentalDb.

**Justification face aux alternatives.**

| | `GenericRepository<T>` + sélection par le modèle (retenu) | `GenericRepository<TContext, T>` | Repositories spécifiques par contexte |
|---|---|---|---|
| Enregistrement de l'énoncé `typeof(IGenericRepository<>)` | Conservé tel quel | Impossible : il faut 2 paramètres de type, ou une interface `IGenericRepository<T>` fermée à la main pour chaque entité | Une ligne par repository |
| Le service doit savoir dans quelle base vit l'entité | Non (`IGenericRepository<Customer>`) | Oui (`IGenericRepository<RentalDbContext, Customer>`) : la couche Service dépend d'un détail de persistance | Non, mais une classe par entité |
| Erreur de configuration | Exception explicite au premier usage (« aucun contexte » ou « ambigu ») | Détectée à la compilation | Détectée à la compilation |
| Coût | `FindEntityType` sur 2 modèles (en mémoire) à chaque création | Nul | Nul, mais beaucoup de code répétitif |

La solution retenue garde le contrat de l'énoncé et cache le choix de la base au service. Les règles « une entité dans un seul contexte » et « un contexte enregistré » sont vérifiées par les deux exceptions du constructeur. `TContext` serait plus sûr à la compilation, mais il ferait fuir la base de données dans la signature de chaque service et casserait l'enregistrement demandé.

### Q2 : où appeler SaveChangesAsync ?

Ni dans le repository, ni directement dans le service sur un DbContext : dans une **unité de travail**, appelée par le **service**.

- **Dans le repository** : chaque `AddAsync` ou `Remove` validerait immédiatement. Une opération métier qui touche plusieurs entités (ajout d'un genre et d'un film, par exemple) ferait plusieurs transactions : pas d'atomicité, plus d'allers-retours, et le repository déciderait de la frontière transactionnelle alors qu'il ne connaît pas le cas d'usage.
- **Le service** connaît le cas d'usage, c'est donc lui qui décide **quand** valider. Mais il ne doit pas dépendre d'un DbContext (règle I.1).
- **Unité de travail** ([Repositories/UnitOfWork.cs](../TP_Refait/Repositories/UnitOfWork.cs)) : `ICatalogUnitOfWork` et `IRentalUnitOfWork`, une par base, qui exposent `SaveChangesAsync()`. Les repositories et l'unité de travail d'une même base partagent la même instance scoped du contexte. Le service fait ses `Add`, `Update` et `Remove` à travers les repositories, puis appelle `_uow.SaveChangesAsync()` **une fois** : une seule transaction SQL pour la base.

Il y a deux unités de travail et non une, car deux bases signifient deux transactions. Une `IUnitOfWork` unique qui ferait `catalog.SaveChanges(); rental.SaveChanges();` donnerait une **fausse** impression d'atomicité. La cohérence entre bases est traitée explicitement (compensation, Q8 et Q10).

## I.3 Repositories spécifiques

- [Repositories/MovieRepository.cs](../TP_Refait/Repositories/MovieRepository.cs) : `IMovieRepository : IGenericRepository<Movie>` avec `GetByGenreAsync(Guid)` et `GetAvailableAsync()`, tous deux avec `Include(m => m.Genre)` (eager loading). Test : `I3_MovieRepository_GetAvailable_et_GetByGenre_avec_Genre_charge`.
- [Repositories/ReviewRepository.cs](../TP_Refait/Repositories/ReviewRepository.cs) : `IReviewRepository` (MongoDB) avec `GetByMovieAsync`, `AddAsync` et `GetAverageRatingAsync`.

### Q3 : pourquoi IReviewRepository n'hérite pas de IGenericRepository<T>

`IGenericRepository<T>` est un **contrat EF Core** :

- `Query()` renvoie un `IQueryable<T>` traduit en SQL par un fournisseur relationnel ;
- `Update` et `Remove` agissent sur le **change tracker** et n'écrivent rien ;
- l'écriture a lieu plus tard, dans `SaveChangesAsync` de l'unité de travail ;
- `GetByIdAsync(object)` s'appuie sur la clé du modèle EF.

MongoDB n'a ni DbContext, ni suivi des modifications, ni unité de travail :

- `InsertOneAsync` écrit **immédiatement** ;
- une mise à jour est un `UpdateOne` avec un filtre ;
- l'identifiant est un `ObjectId` sous forme de chaîne ;
- la moyenne est un pipeline d'agrégation `$match`/`$group`/`$avg`, pas un `GROUP BY`.

Hériter de l'interface générique obligerait à implémenter des méthodes sans sens. `Update` sans suivi, `Remove` qui n'attend pas de SaveChanges, `Query()` passé au fournisseur LINQ de Mongo avec d'autres limites de traduction : ces méthodes lèveraient `NotImplementedException` ou auraient une **sémantique différente** sous la même signature. Cela viole le principe de substitution de Liskov : un service qui reçoit un `IGenericRepository<T>` s'attend à ce que rien ne soit écrit avant SaveChanges. `IReviewRepository` expose donc seulement ce que la couche Service utilise, avec la sémantique réelle de MongoDB.

## I.4 Services et LINQ (dot notation)

[Services/MovieService.cs](../TP_Refait/Services/MovieService.cs), enregistré avec `builder.Services.AddScoped<IMovieService, MovieService>();`.

| N° | Méthode | Test |
|---|---|---|
| 1 | `GetByGenreNameAsync(genreName)` : `Where(m => m.Genre!.Name.ToLower() == name)` | `I4_1_films_du_genre_choisi_insensible_a_la_casse` |
| 2 | `GetAllOrderedByNameThenGenreAsync()` : `OrderBy(m => m.Name).ThenBy(m => m.Genre!.Name)` | `I4_2_tous_les_films_par_nom_puis_genre` |
| 3 | `GetByGenreIdAsync(genreId)` : `IMovieRepository.GetByGenreAsync` | `I4_3_films_par_GenreId` |
| 4 | `GetAvailableByGenreAsync(genreId, sortOrder, page, pageSize)` : `Where(GenreId && IsAvailable)`, `OrderBy`/`OrderByDescending`, `Skip`/`Take` | `I4_4_disponibles_d_un_genre_tri_et_pagination` |

La page Movie/Index du TP2 (tri et pagination) passe aussi par le service (`GetPagedAsync`).

### SQL de la requête n°4 (ToQueryString)

Test `I4_4_SQL_ToQueryString_pagination_en_base_vs_ToList_trop_tot`, avec le genre Science-fiction, `name_desc`, page 3, taille 2 :

```sql
.param set @genreId '3F2B8C4E-5A1D-4E7B-9C60-1D2E3F4A5B6C'
.param set @p2 2
.param set @p 4

SELECT "m0"."Id", "m0"."GenreId", "m0"."IsAvailable", "m0"."Name", "g"."Id", "g"."Name"
FROM (
    SELECT "m"."Id", "m"."GenreId", "m"."IsAvailable", "m"."Name"
    FROM "Movies" AS "m"
    WHERE "m"."GenreId" = @genreId AND "m"."IsAvailable"
    ORDER BY "m"."Name" DESC, "m"."Id"
    LIMIT @p2 OFFSET @p              -- Take(2) -> LIMIT 2 ; Skip((3-1)*2) -> OFFSET 4
) AS "m0"
INNER JOIN "Genres" AS "g" ON "m0"."GenreId" = "g"."Id"
ORDER BY "m0"."Name" DESC, "m0"."Id"
```

La pagination est faite **par SQLite** : `Take` devient `LIMIT`, `Skip` devient `OFFSET`, dans une sous-requête. EF pagine d'abord les films, puis fait la jointure avec Genres pour l'`Include`, pour que la jointure ne fausse pas le nombre de lignes. Le `ThenBy(m => m.Id)` rend le tri déterministe et évite qu'un film apparaisse sur deux pages. Avec page 2 et taille 3, Skip et Take valent tous les deux 3 et EF n'émet qu'**un** paramètre (`LIMIT @p OFFSET @p`).

### Version avec ToList() trop tôt

`GetAvailableByGenreTooEarlyAsync` appelle `.ToListAsync()` juste après le `Where`. Le tri et la pagination sont faits ensuite en LINQ to Objects. SQL réellement envoyé (`GetAvailableByGenreTooEarlySql`) :

```sql
.param set @genreId '3F2B8C4E-5A1D-4E7B-9C60-1D2E3F4A5B6C'

SELECT "m"."Id", "m"."GenreId", "m"."IsAvailable", "m"."Name", "g"."Id", "g"."Name"
FROM "Movies" AS "m"
INNER JOIN "Genres" AS "g" ON "m"."GenreId" = "g"."Id"
WHERE "m"."GenreId" = @genreId AND "m"."IsAvailable"
```

**Ce qui change :**

- **Exécution différée** (bonne version) : tant que la requête est un `IQueryable`, chaque opérateur (`Where`, `OrderBy`, `Skip`, `Take`) ajoute un nœud à l'arbre d'expression. Rien n'est exécuté. Au `ToListAsync()` final, EF traduit **tout** en un seul SQL, et la base ne renvoie que les `pageSize` lignes utiles.
- **Exécution immédiate** (ToList trop tôt) : `ToListAsync()` exécute la requête au point où elle est. Le SQL ne contient plus ni `ORDER BY`, ni `LIMIT`, ni `OFFSET`. **Tous** les films disponibles du genre sont lus, transférés et matérialisés, puis triés et découpés en mémoire (`IEnumerable`). Le résultat affiché est le même (le test le vérifie), mais le coût croît avec la taille de la table et non avec la taille de la page. Avec 100 000 films, on en charge 100 000 pour en afficher 5.

## I.5 Requêtes LINQ avancées (couche Service)

Toutes les requêtes porteuses d'une règle métier sont dans les services. Les repositories ne fournissent que `Query()`, `GetByIdAsync` et les deux méthodes spécifiques.

| N° | Méthode (fichier) | Opérateurs | Test |
|---|---|---|---|
| 5 | `MovieService.GetMovieListAsync` | `Select` vers `MovieListItemVm` : le SQL ne lit que `Name`, `Genre.Name`, `IsAvailable` | `I5_5_projection_MovieListItemVm` |
| 6 | `MovieService.GetMovieCountByGenreAsync` | `GroupBy(m => m.GenreId).Select(g => new { g.Key, Count = g.Count() })` en SQL (`GROUP BY`), puis complétion avec les genres sans film (0) et `OrderByDescending(Count).ThenBy(Name)` | `I5_6_nombre_de_films_par_genre_genres_vides_compris` → SF 5, Action 2, **Drame 0** |
| 7 | `MovieService.SearchAsync(keyword, genreId, onlyAvailable)` | `IQueryable` + `Where` ajoutés **seulement si** le filtre est fourni ; `ToLower().Contains()` → `instr(lower("m"."Name"), @k) > 0` | `I5_7_recherche_filtres_optionnels` (6 combinaisons) |
| 8 | `GenreService.CanDeleteGenreAsync` | `Any` (le genre existe) && `All(m => m.GenreId != id)` (aucun film) | `I5_8_CanDeleteGenre_seulement_sans_film` |
| 9 | `RentalService.GetLastRentalsAsync(customerId, n)` | `OrderByDescending(RentedAt).ThenByDescending(Id).Take(n)` | `I5_9_n_dernieres_locations` |
| 10 | `RentalService.GetMostRentedMoviesAsync(top)` | `GroupBy(MovieId)`, `Count()`, `OrderByDescending`, `Take(top)` en SQL dans RentalDb, puis titres en **une** requête dans CinemaDb | `I5_10_films_les_plus_loues` |
| 11 | `RentalService.GetNeverRentedMoviesAsync` | Ids loués (`Distinct`, RentalDb), `Except` sur les ids du catalogue, `Contains` → `WHERE "Id" IN (...)` (CinemaDb) | `I5_11_films_jamais_loues` |
| 12 | `RentalService.GetAverageRentalsPerCustomerAsync` | `AverageAsync(c => (double)c.Rentals.Count())` : clients sans location comptés à 0 ; 0 s'il n'y a aucun client (`AverageAsync` lève une exception sur une séquence vide) | `I5_12_moyenne_des_locations_par_client` → 5 / 2 = 2,5 |

Remarques :

- n°6 : un `GroupBy` sur `Movies` ne produit **aucun** groupe pour un genre vide. Partir des genres (`Genres.Select(g => new { g.Name, Count = g.Movies.Count() })`) marcherait aussi, mais l'énoncé vise `GroupBy`. La requête groupée part en SQL, puis on complète avec la liste des genres.
- n°11 : les deux tables sont dans deux bases, donc pas de `NOT IN (SELECT …)` possible. On ne transfère que des **entiers** (ids) entre les deux requêtes.

## I.6 Service qui traverse deux contextes : `GetRentalHistoryAsync`

### Q4

**Pourquoi un `join` LINQ entre `Rentals` et `Movies` ne peut pas devenir un seul SQL.** Une requête LINQ to Entities est traduite par **le** fournisseur d'**un** DbContext, sur **une** connexion. `Rental` vient de `RentalDbContext` (fichier `RentalDb.db`) et `Movie` de `ApplicationDbContext` (fichier `CinemaDb.db`). Ce sont deux connexions et deux bases. Aucun SQL unique ne peut joindre ces deux tables : SQLite exigerait un `ATTACH DATABASE`, que EF ne gère pas, et sur SQL Server ce seraient éventuellement deux serveurs. EF Core refuse donc la requête. Il ne fait pas de jointure en mémoire en silence : depuis EF Core 3, une partie non traduisible n'est évaluée côté client que dans le `Select` final. Le test `Q4_join_entre_deux_DbContext_refuse_par_EF` le vérifie :

```
System.InvalidOperationException : Cannot use multiple context instances within a single query execution.
Ensure the query uses a single context instance.
```

**Stratégie en deux requêtes** ([Services/RentalService.cs](../TP_Refait/Services/RentalService.cs), `ToHistoryAsync`) :

1. lecture des locations du client dans RentalDb ;
2. lecture des titres de **tous** les films concernés en **une** requête dans CinemaDb (`Where(m => movieIds.Contains(m.Id))` → `IN (...)`) ;
3. jointure **en mémoire** via un `Dictionary<int, string>` (Id → titre). Un film supprimé donne « (film supprimé) ».

**Risque à éviter : le N+1.** Charger les locations (1 requête), puis faire `FindAsync(rental.MovieId)` **dans la boucle**, coûte 1 + N requêtes : 1 000 locations font 1 001 allers-retours. Ici le nombre de requêtes est **constant : 2**.

Trace capturée par le test `I6_Q4_historique_titres_et_dates_en_deux_requetes` : 4 locations portant sur 3 films distincts, et exactement **2** commandes SQL.

```
Executed DbCommand (1ms) [Parameters=[@customerId='?' (DbType = Int32)]]
SELECT "r"."Id", "r"."CustomerId", "r"."MovieId", "r"."RentedAt"
FROM "Rentals" AS "r"
WHERE "r"."CustomerId" = @customerId
ORDER BY "r"."RentedAt" DESC, "r"."Id" DESC

Executed DbCommand (0ms) [Parameters=[@movieIds1='?', @movieIds2='?', @movieIds3='?']]
SELECT "m"."Id", "m"."GenreId", "m"."IsAvailable", "m"."Name"
FROM "Movies" AS "m"
WHERE "m"."Id" IN (@movieIds1, @movieIds2, @movieIds3)
```

## I.7 Durées de vie

### Q5 : MovieService en singleton

`MovieService` dépend de `IMovieRepository` (scoped), qui dépend du DbContext (scoped, une instance par requête HTTP).

**En Development** (validation des portées active : `ValidateScopes` et `ValidateOnBuild`), l'application **refuse de démarrer**. Test `Q5_Development_validation_des_scopes_refuse_le_demarrage` (enregistrement remplacé par `AddSingleton<IMovieService, MovieService>()`) :

```
Error while validating the service descriptor 'ServiceType: TP_Refait.Services.IMovieService Lifetime: Singleton
ImplementationType: TP_Refait.Services.MovieService': Cannot consume scoped service
'TP_Refait.Repositories.IMovieRepository' from singleton 'TP_Refait.Services.IMovieService'.
```

**En Production** (pas de validation), l'application démarre mais se comporte mal. Test `Q5_Production_dependance_captive_meme_DbContext_pour_toutes_les_requetes` :

- deux portées (deux « requêtes HTTP ») reçoivent la **même** instance de `IMovieService` (`Assert.Same`) ;
- le repository et le DbContext résolus à sa création sont résolus depuis la portée **racine** : **un seul DbContext pour toute l'application** ;
- on modifie le nom du film 1 directement en base ; une lecture avec un contexte neuf voit « Inception (modifié) », mais le service singleton renvoie toujours « Inception ». `FindAsync` trouve l'entité dans le **change tracker** du contexte capturé et ne réinterroge pas la base : **données périmées**.
- Autres effets du même contexte partagé, non reproduits par un test : un DbContext n'est **pas thread-safe**, donc deux requêtes simultanées provoquent `A second operation was started on this context instance before a previous operation completed`. Le change tracker grossit sans fin (fuite mémoire), et un `SaveChanges` d'un utilisateur peut valider des modifications laissées en suspens par un autre.

**Captive dependency** (dépendance captive) : un service à durée de vie **longue** (singleton) garde une référence vers un service à durée de vie **courte** (scoped ou transient). Le service court est « capturé » : il vit aussi longtemps que le singleton au lieu d'être libéré à la fin de sa portée. Règle : un service ne doit dépendre que de services de durée de vie **égale ou plus longue**. Les services sont donc tous `AddScoped`. `IReviewRepository` peut être singleton parce qu'il ne dépend que de `IMongoDatabase`, singleton et thread-safe. `ReviewService` est scoped par simplicité : un scoped peut dépendre d'un singleton.
