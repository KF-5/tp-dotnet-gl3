# TP4 : Architecture en couches, Repository générique et Identity

Dépôt : https://github.com/KF-5/tp-dotnet-gl3 (tag `tp4`).

**Réponses aux questions :**

- Q1 : [InvalidOperationException et deux DbContext](#q1--invalidoperationexception-à-la-résolution-du-repository)
- Q2 : [SaveChangesAsync](#q2--où-appeler-savechangesasync-)
- Q3 : [IReviewRepository](#q3--pourquoi-ireviewrepository-nhérite-pas-de-igenericrepositoryt)
- Q4 : [join entre contextes, N+1](#q4)
- Q5 : [singleton, captive dependency](#q5--movieservice-en-singleton)
- Q6 : [où placer Identity](#q6--où-placer-identity-)
- Q7 : [ordre des middlewares](#q7--inverser-useauthentication-et-useauthorization)
- Q8 : [deux écritures, deux bases](#q8--deux-écritures-dans-deux-bases)
- Q9 : [anonyme ou sans rôle](#q9--anonyme-ou-connecté-sans-le-rôle-sur-authorizeroles--admin)
- Q10 : [concurrence](#q10--concurrence)
- Q11 : [IDOR](#q11--details-dune-location-et-idor)

Autres sections : [SQL n°4 et ToList trop tôt](#sql-de-la-requête-n4-toquerystring), [scénario III](#partie-iii--scénario), [ce qui n'a pas marché](#ce-qui-na-pas-marché-et-comment-je-lai-résolu).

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

---

# Partie II : Identity, utilisateurs, rôles et autorisation

## II.1 Mise en place

### Q6 : où placer Identity ?

**Choix : un troisième contexte dédié, `AppIdentityDbContext`, sur sa propre base `IdentityDb.db`** ([Data/AppIdentityDbContext.cs](../TP_Refait/Data/AppIdentityDbContext.cs), migrations dans `Migrations/Identity`).

Chaque contexte a une responsabilité unique :

- `ApplicationDbContext` (catalogue) décrit **ce qui est loué** : films, genres. Ses données sont publiques.
- `RentalDbContext` (location) décrit **l'activité commerciale** : clients, abonnements, locations.
- Les comptes, eux, relèvent de la **sécurité** : hachés de mots de passe, rôles, jetons, verrouillage. C'est un sous-domaine transverse, avec ses propres contraintes de confidentialité, de sauvegarde et de cycle de vie.

Mettre Identity dans le catalogue mélangerait des données publiques et des secrets. Le mettre dans la location couplerait le métier à un schéma imposé par le framework : sept tables AspNet*, et des migrations qui changent avec les versions d'Identity. Avec un contexte dédié :

- chaque migration ne touche qu'un domaine ;
- la base des comptes peut être protégée ou externalisée (fournisseur d'identité externe) sans toucher au métier ;
- les deux contextes existants ne changent pas. Leurs migrations sont commitées et ne doivent pas être modifiées.

Le coût : `ApplicationUser` ne peut pas avoir de clé étrangère vers `Customer` (voir ci-dessous). C'est le même compromis que `Rental.MovieId` depuis le TP3.

### ApplicationUser : City et CustomerId sans clé étrangère

[Models/ApplicationUser.cs](../TP_Refait/Models/ApplicationUser.cs) :

```csharp
public class ApplicationUser : IdentityUser
{
    public string? City { get; set; }
    public int? CustomerId { get; set; }   // référence LOGIQUE vers RentalDb.Customers
}
```

**Pourquoi pas de clé étrangère.**

- `AspNetUsers` est dans `IdentityDb.db` et `Customers` dans `RentalDb.db`. Une contrainte `FOREIGN KEY` ne peut référencer qu'une table de la **même base**, en SQLite comme en SQL Server.
- EF Core ne peut pas déclarer une navigation vers une entité d'un **autre** DbContext. `Customer` n'est pas dans le modèle d'`AppIdentityDbContext` : l'ajouter recréerait une table `Customers` dans IdentityDb.
- L'intégrité est donc garantie par le code (`IUserCustomerService`, voir Q8).
- `CustomerId` est **nullable** : entre la création du compte et celle du client, le lien n'existe pas encore.

Toutes les références à `IdentityUser` utilisent `ApplicationUser` : `IdentityDbContext<ApplicationUser>`, `AddDefaultIdentity<ApplicationUser>`, `UserManager<ApplicationUser>` et `SignInManager<ApplicationUser>` dans les pages scaffoldées et `_LoginPartial`.

### Enregistrement et pipeline (Program.cs)

```csharp
builder.Services.AddDbContext<AppIdentityDbContext>(o => o.UseSqlite(builder.Configuration.GetConnectionString("IdentityConnection")));
builder.Services.AddDefaultIdentity<ApplicationUser>(o => o.SignIn.RequireConfirmedAccount = false)
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppIdentityDbContext>();
builder.Services.AddRazorPages();
builder.Services.Configure<IdentityOptions>(o =>            // II.1.6
{
    o.Password.RequiredLength = 8;
    o.Password.RequireDigit = true;
    o.Password.RequireUppercase = true;
    o.Password.RequireLowercase = true;
    o.Password.RequireNonAlphanumeric = false;
});
…
app.UseAuthentication();
app.UseAuthorization();
…
app.MapRazorPages();
```

Test de la politique de mot de passe, `II1_6_politique_de_mot_de_passe` :

| Mot de passe | Message |
|---|---|
| `abcdefgh` | « Passwords must have at least one digit ('0'-'9'). » |
| `abcdefg1` | « Passwords must have at least one uppercase ('A'-'Z'). » |
| `Abcde12` | « Passwords must be at least 8 characters. » |

### Q7 : inverser UseAuthentication et UseAuthorization

**Test réalisé.** Inversion temporaire dans `Program.cs` (`app.UseAuthorization(); app.UseAuthentication();`), puis exécution des tests d'autorisation et du scénario. Le code a été restauré ensuite.

**Comportement observé :**

| Requête | Ordre correct | Ordre inversé |
|---|---|---|
| Anonyme → `/Movie` (`[AllowAnonymous]`) | 200 | 200 (inchangé) |
| Anonyme → `/Rental/MesLocations` | 302 Login | 302 Login (inchangé) |
| **Client connecté** → `/Genre/Create` (Admin) | 302 **AccessDenied** | 302 **Login** |
| **Admin connecté** → `/Genre/Create` | 200 | 302 **Login** |
| Client connecté → `POST /Rental/Louer/2` | 302 /Rental/MesLocations | 302 **Login**, aucune location |
| Client connecté → `/Movie` (menu) | lien « Mes locations » affiché | lien « Mes locations » **affiché** |

Trace (test S4 avec l'ordre inversé) :

```
POST /Rental/Louer/2 -> 302 Found Location: http://localhost/Identity/Account/Login?ReturnUrl=%2FRental%2FLouer%2F2
```

**Explication.** `UseAuthorization` évalue la politique de l'endpoint (`[Authorize]`, `[Authorize(Roles = "Admin")]`) avec `HttpContext.User`. C'est `UseAuthentication` qui remplit `User` à partir du cookie `.AspNetCore.Identity.Application`. Inversés, l'autorisation s'exécute **avant** la lecture du cookie : l'utilisateur est vu comme **anonyme**. Toute ressource protégée déclenche donc un *challenge*, c'est-à-dire une redirection vers la page de connexion, même pour l'admin. Après connexion, il est renvoyé vers la page demandée puis de nouveau vers la connexion : une boucle. Le middleware d'authentification s'exécute ensuite, donc les pages anonymes affichent l'utilisateur comme connecté (menu, `_LoginPartial`). L'application est incohérente : connecté dans les vues, anonyme pour les règles d'accès.

### II.1.7 Migration et base

```
$ dotnet ef migrations add InitialIdentity --context AppIdentityDbContext --output-dir Migrations/Identity
$ dotnet ef database update --context AppIdentityDbContext
```

Extrait de la migration générée ([Migrations/Identity/20261221181100_InitialIdentity.cs](../TP_Refait/Migrations/Identity/20261221181100_InitialIdentity.cs)) :

```csharp
migrationBuilder.CreateTable(
    name: "AspNetUsers",
    columns: table => new
    {
        Id = table.Column<string>(type: "TEXT", nullable: false),
        City = table.Column<string>(type: "TEXT", nullable: true),
        CustomerId = table.Column<int>(type: "INTEGER", nullable: true),
        UserName = …
```

Tables et colonnes lues dans `IdentityDb.db` (`sqlite_master` et `pragma_table_info`, test `II1_7_tables_AspNet_et_colonnes_City_CustomerId`) :

```
Tables : AspNetRoleClaims, AspNetRoles, AspNetUserClaims, AspNetUserLogins, AspNetUserRoles, AspNetUserTokens, AspNetUsers
AspNetUsers : Id TEXT NOT NULL, City TEXT NULL, CustomerId INTEGER NULL, UserName TEXT NULL, NormalizedUserName TEXT NULL,
              Email TEXT NULL, NormalizedEmail TEXT NULL, EmailConfirmed INTEGER NOT NULL, PasswordHash TEXT NULL,
              SecurityStamp TEXT NULL, ConcurrencyStamp TEXT NULL, PhoneNumber TEXT NULL, PhoneNumberConfirmed INTEGER NOT NULL,
              TwoFactorEnabled INTEGER NOT NULL, LockoutEnd TEXT NULL, LockoutEnabled INTEGER NOT NULL, AccessFailedCount INTEGER NOT NULL
```

Aucune contrainte `FOREIGN KEY` sur `CustomerId`.

### II.1.8 Scaffolding Register, Login, Logout

```
$ dotnet add package Microsoft.VisualStudio.Web.CodeGeneration.Design   # retiré après génération
$ dotnet aspnet-codegenerator identity -dc TP_Refait.Data.AppIdentityDbContext --files "Account.Register;Account.Login;Account.Logout"
```

Générés : `Areas/Identity/Pages/Account/{Register,Login,Logout}.cshtml(.cs)` et `Views/Shared/_LoginPartial.cshtml`. Les autres pages (AccessDenied, Manage…) viennent de `Microsoft.AspNetCore.Identity.UI`.

Ajout de City dans [Register.cshtml.cs](../TP_Refait/Areas/Identity/Pages/Account/Register.cshtml.cs) :

- **InputModel** : `[Required(ErrorMessage = "La ville est obligatoire."), StringLength(100), Display(Name = "Ville")] public string City`.
- **Vue** [Register.cshtml](../TP_Refait/Areas/Identity/Pages/Account/Register.cshtml) : champ `Input.City` entre l'e-mail et le mot de passe.
- **OnPostAsync** : `user.City = Input.City.Trim();` avant `CreateAsync`. Après la création : `AddToRoleAsync(user, "Customer")`, puis création du client (II.2).

## II.2 Inscription liée au client

Après `CreateAsync`, `Register` appelle `IUserCustomerService.EnsureCustomerAsync(user)` ([Services/UserCustomerService.cs](../TP_Refait/Services/UserCustomerService.cs)). Cette méthode crée un `Customer` dont le nom est l'e-mail (abonnement Standard) dans `RentalDb.db`, puis enregistre `user.CustomerId` dans `IdentityDb.db`.

Écart : l'énoncé dit « dans le catalogue », mais `Customer` est dans le contexte de **location** depuis le TP3.

### Q8 : deux écritures dans deux bases

**Le problème.** L'inscription fait trois écritures dans deux bases, sans transaction commune :

1. `AspNetUsers` (IdentityDb) ;
2. `Customers` (RentalDb) ;
3. `AspNetUsers.CustomerId` (IdentityDb).

Si (2) échoue (base de location indisponible, verrou SQLite, erreur de validation), l'utilisateur existe et peut se connecter, mais il **n'a pas de client**. Toute location échouerait (« Client introuvable »). Si (3) échoue, il reste un `Customer` **orphelin** et le compte ne le connaît pas. Une nouvelle tentative naïve créerait alors un **doublon**.

**Stratégie 1 : compensation.** On essaie (2) et (3). En cas d'échec, on annule (1) avec `DeleteAsync(user)` et on affiche « inscription impossible, réessayez ».

- Avantage : l'état est cohérent tout de suite.
- Limites :
  - la compensation **peut elle-même échouer** : panne pendant l'annulation, ou processus arrêté entre les deux écritures. On revient alors au cas incohérent, sans mécanisme de reprise ;
  - un incident sur la base de location **empêche de s'inscrire**, alors que rien n'oblige à avoir un client avant la première location ;
  - si (2) a réussi et (3) a échoué, il faut aussi supprimer le `Customer` : deux compensations sur deux bases.

**Stratégie 2 (retenue) : création paresseuse et idempotente du Customer.** L'inscription tente (2) et (3). Un échec est **journalisé sans faire échouer l'inscription**. Chaque action qui a besoin du client appelle `EnsureCustomerAsync` : `Louer`, `MesLocations` et `Details` passent par `GetCustomerIdAsync(_userManager.GetUserId(User))`. Cette méthode :

1. si `user.CustomerId` pointe sur un client qui existe → le renvoie ;
2. sinon cherche un `Customer` qui porte **déjà** l'e-mail de l'utilisateur (cas « (2) réussi, (3) échoué ») → le **réutilise**, sans doublon ;
3. sinon crée le `Customer` ;
4. enregistre `CustomerId` sur l'utilisateur.

Pourquoi c'est la plus robuste :

- elle **converge** quel que soit le point de panne. Toute exécution reprend là où la précédente s'est arrêtée, ce qui en fait une opération idempotente ;
- elle n'a pas besoin d'une compensation qui peut échouer à son tour ;
- une panne de la base de location n'empêche ni l'inscription ni la connexion.

Tests :

- `Q8_client_manquant_cree_a_la_premiere_action` : utilisateur sans client. Sa première visite de Mes locations crée le client et pose le lien.
- `Q8_client_cree_mais_lien_non_enregistre_pas_de_doublon` : client existant sans lien. Il est réutilisé et il n'y a qu'un seul `Customer` pour l'e-mail.
- `II2_inscription_avec_ville_cree_utilisateur_et_client` : le cas normal.

## II.3 Rôles et données initiales

[Data/IdentitySeeder.cs](../TP_Refait/Data/IdentitySeeder.cs), appelé dans `Program.cs` avant `app.Run()` :

- il crée les rôles `Admin` et `Customer` s'ils sont absents ;
- il crée le compte `AdminSeed:Email` (`admin@cinema.local`, dans `appsettings.json` : ce n'est pas un secret) avec le mot de passe `AdminSeed:Password`, puis l'ajoute au rôle Admin ;
- il est idempotent : il peut tourner à chaque démarrage (test `II3_roles_et_admin_crees_au_demarrage`) ;
- si la base Identity n'est pas migrée, ou si le mot de passe est absent, il **journalise un avertissement** et ne crée pas l'admin. Il ne plante pas.

**Le mot de passe n'est ni dans le code ni dans un fichier versionné.** Il est lu par la configuration standard d'ASP.NET Core :

```csharp
var password = config["AdminSeed:Password"];   // IConfiguration
```

Cette clé est alimentée par :

- **User Secrets** en Development. `WebApplication.CreateBuilder` les ajoute automatiquement quand `UserSecretsId` est présent dans le `.csproj`. Le fichier est stocké **hors du dépôt**, dans `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json` :
  ```
  $ dotnet user-secrets init
  $ dotnet user-secrets set "AdminSeed:Password" "<mot de passe>"
  $ dotnet user-secrets list
  AdminSeed:Password = ********
  ```
- **une variable d'environnement** ailleurs (Production, CI). `__` remplace `:` :
  ```powershell
  $env:AdminSeed__Password = "<mot de passe>"
  ```
- **les tests** : la fabrique génère un mot de passe aléatoire à chaque exécution et l'injecte dans la configuration.

Le test `II3_mot_de_passe_admin_absent_du_depot` vérifie qu'aucun `appsettings*.json` ne contient de clé `Password`.

## II.4 Autorisation

| Ressource | Règle | Implémentation |
|---|---|---|
| Liste et détails des films | Anonyme | `[AllowAnonymous]` sur `Movie/Index` et `Movie/Details` (et sur `Genre/Index`) |
| Création, édition, suppression de Genre et Movie | Rôle Admin | `[Authorize(Roles = "Admin")]` sur `MovieController` et `GenreController` |
| Louer, Mes locations | Authentifié | `[Authorize]` sur `RentalController` |
| Liste des utilisateurs | Rôle Admin | `[Authorize(Roles = "Admin")]` sur `UserManagementController` |

Choix pour ce que le tableau ne précise pas :

- `GenreController` n'avait que Index et Create au TP2. **Edit et Delete** sont ajoutés, car la règle II.4 les cite. Delete utilise `CanDeleteGenreAsync` (n°8).
- `CustomerController` (TP3 : liste et création de clients) passe en **Admin**, car il expose des données personnelles.
- Les actions TP1 de démonstration (`ByRelease`, `MovieCustomers`, `CustomerDetails`) et `AddReview` (TP3) restent **anonymes**, comme avant.
- Le menu n'affiche « Mes locations » qu'aux utilisateurs connectés et « Utilisateurs » qu'aux admins.

**UserManagement** ([Controllers/UserManagementController.cs](../TP_Refait/Controllers/UserManagementController.cs)) : `_userManager.Users.OrderBy(u => u.Email).Select(u => new UserListItemVm { Email, City, CustomerId })`. Il passe par `UserManager`, jamais par le DbContext.

Tests : `Q9_Admin_anonyme_login_client_access_denied_admin_ok` (8 URL × 3 profils), `II4_consultation_anonyme`, `II4_Louer_et_MesLocations_authentifie` et `II4_UserManagement_emails_et_villes`.

### Q9 : anonyme ou connecté sans le rôle sur `[Authorize(Roles = "Admin")]`

| Profil | Résultat d'autorisation | Réponse HTTP observée |
|---|---|---|
| Anonyme | non **authentifié** → *Challenge* | `302 Found`, `Location: /Identity/Account/Login?ReturnUrl=%2FGenre%2FCreate` |
| Connecté, rôle Customer | authentifié mais **non autorisé** → *Forbid* | `302 Found`, `Location: /Identity/Account/AccessDenied?ReturnUrl=%2FGenre%2FCreate`, puis `200` « Access denied » |
| Connecté, rôle Admin | autorisé | `200 OK` |

Trace (test `Q9_…`, 8 URL testées, toutes identiques) :

```
/Genre/Create anonyme : 302 http://localhost/Identity/Account/Login?ReturnUrl=%2FGenre%2FCreate
/Genre/Create client  : 302 http://localhost/Identity/Account/AccessDenied?ReturnUrl=%2FGenre%2FCreate
/Genre/Create admin   : 200
/UserManagement anonyme : 302 http://localhost/Identity/Account/Login?ReturnUrl=%2FUserManagement
/UserManagement client  : 302 http://localhost/Identity/Account/AccessDenied?ReturnUrl=%2FUserManagement
/UserManagement admin   : 200
```

La différence correspond à **401** (« qui êtes-vous ? ») et **403** (« je sais qui vous êtes, c'est interdit »). Avec l'authentification par **cookie** d'Identity, le gestionnaire traduit ces deux cas en **redirections 302** vers des pages HTML : `LoginPath` pour le challenge (401), `AccessDeniedPath` pour le forbid (403). Une API avec JWT Bearer renverrait directement `401 Unauthorized` (avec `WWW-Authenticate: Bearer`) et `403 Forbidden`.

## II.5 Louer un film

[Controllers/RentalController.cs](../TP_Refait/Controllers/RentalController.cs) :

```csharp
[HttpPost("Rental/Louer/{movieId:int}")]
[ValidateAntiForgeryToken]
public async Task<IActionResult> Louer(int movieId)
{
    var customerId = await _userCustomers.GetCustomerIdAsync(_userManager.GetUserId(User)); // 1 (+ Q8)
    if (customerId == null) return Challenge();
    if (!await _movieService.ExistsAsync(movieId)) return NotFound();                      // 2 : existe
    var error = await _rentalService.RentAsync(movieId, customerId.Value);                  // 2 : disponible ; 3
    if (error != null) { TempData["Error"] = error; return RedirectToAction("Details", "Movie", new { id = movieId }); }
    TempData["Success"] = "Location enregistrée.";
    return RedirectToAction(nameof(MesLocations));                                          // 4
}
```

- `RentalService.RentAsync` vérifie `IsAvailable`, passe le film à `false` (CinemaDb), crée le `Rental` (RentalDb) et compense si la deuxième écriture échoue.
- `MesLocations` appelle `GetRentalHistoryAsync(customerId de l'utilisateur courant)`. **Aucun identifiant ne vient de la requête**, donc on ne peut pas lire les locations d'un autre client (test `II5_Louer_puis_MesLocations_seulement_les_miennes`).
- L'ancienne action TP3 `POST /Movie/Rent/{id}`, où le client était choisi dans une liste, est **supprimée** : n'importe qui pouvait louer au nom de n'importe quel client.

### Q10 : concurrence

**Scénario de double location sans protection.** Deux clients A et B, film 7 disponible, deux requêtes HTTP traitées en parallèle (deux DbContext) :

| t | Requête A | Requête B |
|---|---|---|
| t0 | `SELECT … WHERE Id = 7` → `IsAvailable = 1` | |
| t1 | | `SELECT … WHERE Id = 7` → `IsAvailable = 1` |
| t2 | `UPDATE Movies SET IsAvailable = 0 WHERE Id = 7` (1 ligne) | |
| t3 | `INSERT INTO Rentals (MovieId = 7, CustomerId = A)` | |
| t4 | | `UPDATE Movies SET IsAvailable = 0 WHERE Id = 7` (1 ligne : **rien ne l'empêche**) |
| t5 | | `INSERT INTO Rentals (MovieId = 7, CustomerId = B)` |

Les deux vérifications `if (!movie.IsAvailable)` ont réussi, car elles portaient sur une lecture **antérieure** à l'écriture de l'autre. Résultat : **deux locations** pour un seul exemplaire. C'est la condition de course *check-then-act* : vérifier, puis agir.

**Protection implémentée : `[ConcurrencyCheck]` sur `Movie.IsAvailable`** (déjà posé au TP3, [Models/Movie.cs](../TP_Refait/Models/Movie.cs)). EF ajoute la valeur **lue** de la colonne dans le `WHERE` de l'`UPDATE` :

```sql
UPDATE "Movies" SET "IsAvailable" = @p0
WHERE "Id" = @p1 AND "IsAvailable" = @p2      -- @p2 = 1 (valeur lue à t1)
RETURNING 1;
```

À t4, la ligne vaut déjà `0`, donc **0 ligne modifiée**. EF lève `DbUpdateConcurrencyException` : « The database operation was expected to affect 1 row(s), but actually affected 0 row(s); data may have been modified or deleted since entities were loaded. »

**Comportement quand l'exception est levée** (`RentalService.RentAsync`) :

- l'exception est interceptée, **aucun `Rental` n'est créé**. L'écriture du catalogue a lieu **avant** celle de la location, donc la seconde requête s'arrête avant d'écrire dans RentalDb ;
- l'utilisateur est redirigé vers la fiche du film avec le message métier « Ce film vient d'être loué par quelqu'un d'autre. » ;
- on ne réessaie **pas** automatiquement : recharger les valeurs et écraser (*client wins*) ferait exactement la double location.

`[ConcurrencyCheck]` plutôt que `RowVersion` :

- SQLite n'a pas de type `rowversion` généré par la base. Il faudrait l'émuler avec un trigger ou une valeur gérée par l'application ;
- seule la colonne `IsAvailable` porte l'invariant ;
- un `RowVersion` ferait aussi échouer les mises à jour concurrentes **sans rapport**, comme un renommage par l'admin.

Tests :

- `Q10_deux_clients_au_meme_instant_une_seule_location` : reproduit t1 à t4 avec deux portées. La deuxième obtient le message et une seule location existe.
- `Q10_ConcurrencyCheck_UPDATE_conditionnel_et_exception` : deux DbContext bruts, et la deuxième sauvegarde lève `DbUpdateConcurrencyException`.

### Q11 : Details d'une location et IDOR

Action `GET /Rental/Details/{id}` ([RentalController](../TP_Refait/Controllers/RentalController.cs), vue [Views/Rental/Details.cshtml](../TP_Refait/Views/Rental/Details.cshtml)).

**La faille.** Première version du service :

```csharp
var rental = await _rentals.Query().Where(r => r.Id == rentalId).FirstOrDefaultAsync();
```

Le client B, connecté, remplace l'identifiant dans l'URL par celui d'une location de A. Les ids sont des entiers séquentiels, donc faciles à deviner. B **lit la location de A**. Démonstration : version vulnérable remise temporairement, puis tests Q11 :

```
B -> /Rental/Details/1 : 200        (attendu 404)
Q11_service_controle_de_propriete : Expected: null
  Actual: RentalHistoryItemVm { MovieId = 5, MovieName = "Q11 service", RentalId = 2, … }
```

`[Authorize]` ne protège pas ce cas : B **est** authentifié. Le problème n'est pas l'authentification mais l'**autorisation au niveau de l'objet**.

**La correction : contrôle de propriété dans le service** ([Services/RentalService.cs](../TP_Refait/Services/RentalService.cs), `GetRentalDetailsAsync`). Le client propriétaire fait partie de la requête :

```csharp
.Where(r => r.Id == rentalId && r.CustomerId == customerId)   // customerId = utilisateur courant
```

`customerId` vient de l'utilisateur authentifié (`_userManager.GetUserId(User)` → `CustomerId`), **jamais** de la requête. Une location d'un autre client donne `null`, donc **404**, comme une location inexistante : on ne révèle même pas qu'elle existe (un 403 confirmerait l'id). Le contrôle est dans le **service** et non dans le contrôleur : tout futur appelant, API ou autre page, en bénéficie.

Après correction :

```
B -> /Rental/Details/1 : 404
```

**Nom de la vulnérabilité :** **IDOR**, *Insecure Direct Object Reference* (référence directe non sécurisée à un objet). C'est un cas de **Broken Access Control** (OWASP Top 10, A01), que l'OWASP API Security appelle **BOLA**, *Broken Object Level Authorization*.

---

# Partie III : scénario

Application réelle : bases SQLite vides créées par `dotnet ef database update` (trois contextes), puis `dotnet run`. L'admin est créé au démarrage depuis les User Secrets. Trace curl (cookies dans des fichiers `.jar`, jeton anti-falsification lu dans le formulaire de la page) :

```
### 1. Anonyme ouvre le catalogue
$ curl -s http://localhost:5199/Movie
HTTP 200
films : Gladiator,Inception,Interstellar,
lien « Mes locations » : 0 occurrence(s)

### 2. Anonyme tente /Rental/MesLocations
$ curl -s -i http://localhost:5199/Rental/MesLocations
HTTP/1.1 302 Found
Location: http://localhost:5199/Identity/Account/Login?ReturnUrl=%2FRental%2FMesLocations

### 3. Inscription avec ville
$ curl -i -X POST http://localhost:5199/Identity/Account/Register -d Input.Email=sami@exemple.tn -d Input.City=Sfax
       -d Input.Password=*** -d Input.ConfirmPassword=*** -d __RequestVerificationToken=...
HTTP/1.1 302 Found
Location: /
Set-Cookie: .AspNetCore.Identity.Application=...; path=/; samesite=lax; httponly
(vérification, page /Customer en admin)  <td>sami@exemple.tn</td> <td>sami@exemple.tn</td> <td>Standard</td>
(vérification, page /UserManagement)     sami@exemple.tn  Sfax  3        <- CustomerId = 3

### 4. Client loue un film disponible (Gladiator, id 2)
$ curl -i -X POST http://localhost:5199/Rental/Louer/2 -d __RequestVerificationToken=...   (cookie du client)
HTTP/1.1 302 Found
Location: /Rental/MesLocations
$ curl -s http://localhost:5199/Rental/MesLocations
<div id="success">Location enregistrée.</div>  <td>Gladiator</td> <td>21/12/2026 19:23</td>
$ curl -s http://localhost:5199/Movie/Details/2
<dt>Disponible:</dt> <dd>Non</dd>

### 5. Même client loue le même film
HTTP/1.1 302 Found
Location: /Movie/Details/2
<div class="alert alert-danger" id="error">Ce film est déjà loué.</div>

### 6. Client tente Genre/Create
HTTP/1.1 302 Found
Location: http://localhost:5199/Identity/Account/AccessDenied?ReturnUrl=%2FGenre%2FCreate
après redirection : HTTP 200 http://localhost:5199/Identity/Account/AccessDenied?ReturnUrl=%2FGenre%2FCreate
<h1 class="text-danger">Access denied</h1>

### 7. Admin crée un genre
(connexion admin) HTTP/1.1 302 Found   Location: /
$ curl -i -X POST http://localhost:5199/Genre/Create -d Name=Comédie -d __RequestVerificationToken=...
HTTP/1.1 302 Found
Location: /Genre
/Genre : Action, Comédie, Drame, Science-fiction

### 8. Admin ouvre la liste des utilisateurs
$ curl -s http://localhost:5199/UserManagement   (cookie admin)
HTTP 200
 admin@cinema.local
 sami@exemple.tn  Sfax  3
```

Le même scénario est automatisé dans `TP4ScenarioTests` (S1 à S8, exécutés dans l'ordre sur une même instance). Sortie :

```
S1  GET /Movie -> 200 OK   [catalogue]
S2  GET /Rental/MesLocations -> 302 Found Location: http://localhost/Identity/Account/Login?ReturnUrl=%2FRental%2FMesLocations
S3  POST /Identity/Account/Register -> 302 Found Location: /
    AspNetUsers : Email=scenario-…@test.local City=Nabeul CustomerId=3
    Customers   : Id=3 Name=scenario-…@test.local
S4  POST /Rental/Louer/2 -> 302 Found Location: /Rental/MesLocations
    Movies.IsAvailable(Gladiator) = false ; Rentals : 1 ligne
S5  POST /Rental/Louer/2 -> 302 Found Location: /Movie/Details/2
    Message : Ce film est déjà loué.
S6  GET /Genre/Create -> 302 Found Location: http://localhost/Identity/Account/AccessDenied?ReturnUrl=%2FGenre%2FCreate
S7  POST /Genre/Create -> 302 Found Location: /Genre
S8  GET /UserManagement -> 200 OK
      admin@cinema.local |
      scenario-…@test.local | Nabeul
```

---

# Tests

```
$ dotnet build
    0 Avertissement(s)
    0 Erreur(s)

$ dotnet ef migrations list --context ApplicationDbContext   (base vide)
20261205090729_InitialCreate (Pending) … 20261205091952_MovieValidation (Pending)      7 migrations
$ dotnet ef migrations list --context RentalDbContext
20261205090837_InitialRental (Pending) … 20261205091850_SeedRental (Pending)          3 migrations
$ dotnet ef migrations list --context AppIdentityDbContext
20261221181100_InitialIdentity (Pending)                                              1 migration
$ dotnet ef database update --context <chacun des trois>
Done.
$ dotnet ef migrations has-pending-model-changes --context <chacun des trois>
No changes have been made to the model since the last migration.

$ dotnet test
Réussi!  - échec : 0, réussite : 117, ignorée(s) : 0, total : 117
```

| Fichier | Contenu |
|---|---|
| `TP4PartITests.cs` | Q1 (erreur et correction), I.3, I.4 n°1 à 4, SQL n°4 / ToList trop tôt, I.5 n°5 à 12, Q4 (2 requêtes, join refusé), Q5 (Development et Production) |
| `TP4PartIITests.cs` | II.1.6, II.1.7, II.2, Q8 (deux cas), II.3, Q9, II.4, II.5, Q10 (deux tests), Q11 (HTTP et service), scénario III S1 à S8 |
| `TP1Tests.cs`, `TP2Tests.cs`, `TP3Tests.cs` | Tests des TP précédents, adaptés : client connecté en admin pour les pages devenues Admin ; location par `/Rental/Louer` ; le cas « client inconnu » est testé sur le service, car il n'est plus atteignable par HTTP |

MongoDB doit tourner sur `localhost:27017` pour les tests d'avis. Chaque fabrique de test utilise ses propres bases SQLite temporaires migrées et sa propre base Mongo, supprimée à la fin.

---

# Ce qui n'a pas marché et comment je l'ai résolu

1. **Q1 : `Unable to resolve service for type 'Microsoft.EntityFrameworkCore.DbContext'`** au premier lancement avec `GenericRepository(DbContext)`. Cause et solution : voir Q1. Chaque contexte est exposé comme `DbContext`, et le repository choisit celui dont le modèle contient `T`.
2. **Seed de la fabrique de tests : récursion.** La première version de `TP4AppFactory.Seed` appelait `Services.CreateScope()` pour obtenir le `RentalDbContext`. Or `Services` démarre le serveur, qui appelait `CreateHost`, qui appelait `Seed`… Correction : un second point d'extension `SeedRental(RentalDbContext)`, appelé dans `CreateHost` avec le contexte de la même portée.
3. **SQL n°4 : un seul paramètre pour Skip et Take.** Avec page 2 et taille 3, EF a émis `LIMIT @p OFFSET @p`, car les deux valeurs sont égales et EF réutilise le paramètre. Le test utilise page 3 et taille 2 pour un SQL lisible (`LIMIT @p2 OFFSET @p`).
4. **Un test faux** (n°7) : j'attendais « Blade Runner » pour le mot-clé `in`, mais le titre ne contient pas « in ». J'ai corrigé le test, pas le code.
5. **Vulnérabilités NuGet.** `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.12 était signalé (GHSA-47j5-f64q-w7xc, GHSA-fq9x-gv3c-8fxr). Les versions 10.0.14+ exigent EF Core ≥ même version (erreur NU1605). Tous les paquets EF Core et Identity sont alignés sur **10.0.16**, sans changement de modèle : `has-pending-model-changes` ne signale rien pour les trois contextes. `dotnet-ef` est passé en 10.0.16. Le paquet de scaffolding (`Microsoft.VisualStudio.Web.CodeGeneration.Design`, qui tire des `NuGet.*` signalés) est retiré après génération.
6. **Admin introuvable dans les tests.** Au démarrage, `Program.cs` lance le seeder **avant** que la fabrique de tests ait migré `IdentityDb`, donc le seeder s'arrête (« migrations en attente »). Correction : la fabrique relance `IdentitySeeder.SeedAsync` après les migrations. Le seeder est idempotent.
7. **Tests TP1 à TP3 cassés par l'autorisation** : 302 vers Login sur Create, Edit, Delete et Customer. Les tests utilisent maintenant un client connecté en admin par la vraie page de connexion. Un test d'avis prenait son jeton anti-falsification sur `/Movie/Create`, devenue Admin : il le prend maintenant sur la fiche du film.
8. **Encodage dans curl (Git Bash)** : `--data-urlencode "Name=Comédie"` a envoyé `%E9` (Latin-1) au lieu de `%C3%A9`, et le genre a été enregistré avec un caractère invalide. Le genre a été supprimé par l'admin (Delete du TP4), puis recréé avec `--data "Name=Com%C3%A9die"`.
9. **Avertissements xUnit1031** (`.Result` dans des tests synchrones) : les tests concernés sont passés en `async Task`, et le build revient à 0 avertissement.

# Écarts assumés par rapport à l'énoncé

- `CatalogDbContext` s'appelle `ApplicationDbContext` (TP2), et `Customer` est dans `RentalDbContext` (TP3). Les renommer ou les déplacer imposerait de réécrire des migrations commitées.
- `IGenericRepository<T>` expose en plus `IQueryable<T> Query()`, ce que l'énoncé autorise en I.5.
- `POST /Movie/Rent/{id}` (TP3) est remplacé par `POST /Rental/Louer/{movieId}`.
- Genre Edit et Delete sont créés (cités en II.4). Les pages Customer sont réservées à l'Admin. `AddReview` reste anonyme.
- Le compte rendu est ce fichier Markdown, versionné avec le code. Les « captures » sont des traces texte (curl et sorties de tests) : elles sont reproductibles avec les commandes indiquées.
