# TP .NET GL3 : ASP.NET Core MVC (.NET 10)

| TP | Tag | Compte rendu |
|---|---|---|
| TP1 : ASP.NET Core MVC et routage | `tp1` | [docs/TP1.md](docs/TP1.md) |
| TP2 : Entity Framework Core et CRUD | `tp2` | [docs/TP2.md](docs/TP2.md) |
| TP3 : relations, seed data, deux DbContext et MongoDB | `tp3` | [docs/TP3.md](docs/TP3.md) |
| TP4 : services, Repository générique, LINQ, Identity (Q1 à Q11) | `tp4` | [docs/TP4.md](docs/TP4.md), PDF : [docs/TP4_compte_rendu.pdf](docs/TP4_compte_rendu.pdf) |

## Lancer

Prérequis : SDK .NET 10, outil `dotnet-ef`, MongoDB sur `localhost:27017` (avis).

```
cd TP_Refait
dotnet ef database update --context ApplicationDbContext
dotnet ef database update --context RentalDbContext
dotnet ef database update --context AppIdentityDbContext
dotnet user-secrets set "AdminSeed:Password" "<mot de passe : 8+ caractères, un chiffre, une majuscule>"
dotnet run
```

Le compte administrateur `admin@cinema.local` est créé au démarrage avec ce mot de passe. Le mot de passe est lu dans les User Secrets, ou dans la variable d'environnement `AdminSeed__Password`. Il n'est jamais versionné.

## Tests

```
dotnet test
```
