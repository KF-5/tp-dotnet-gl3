using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MongoDB.Driver;
using TP_Refait.Data;

namespace TP_Refait.Tests;

// Fabrique de l'application pour les tests d'intégration HTTP.
// Chaque fabrique a ses propres bases SQLite (fichiers temporaires vides) auxquelles on applique
// les VRAIES migrations (Database.Migrate), et sa propre base MongoDB de test.
public class TestAppFactory : WebApplicationFactory<Program>
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "tp_refait_tests", Guid.NewGuid().ToString("N"));

    public string MongoDatabaseName { get; } = "CinemaReviews_Tests_" + Guid.NewGuid().ToString("N");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_dir);
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={Path.Combine(_dir, "CinemaDb.db")}",
                ["ConnectionStrings:DefaultConnection2"] = $"Data Source={Path.Combine(_dir, "RentalDb.db")}",
                // Base MongoDB propre à la fabrique ; échec rapide (3 s) si MongoDB ne répond pas.
                ["ConnectionStrings:MongoDb"] =
                    $"mongodb://localhost:27017/{MongoDatabaseName}?serverSelectionTimeoutMS=3000",
            }));
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        catalog.Database.Migrate();
        var rental = scope.ServiceProvider.GetRequiredService<RentalDbContext>();
        rental.Database.Migrate();
        Seed(catalog);
        SeedRental(rental);
        return host;
    }

    // Données propres à une classe de tests (aucune par défaut).
    protected virtual void Seed(ApplicationDbContext catalog) { }
    protected virtual void SeedRental(RentalDbContext rental) { }

    // Accès direct à la base du catalogue pour préparer ou vérifier un test.
    public T WithCatalog<T>(Func<ApplicationDbContext, T> action)
    {
        using var scope = Services.CreateScope();
        return action(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    // Accès direct à la base de location.
    public T WithRental<T>(Func<RentalDbContext, T> action)
    {
        using var scope = Services.CreateScope();
        return action(scope.ServiceProvider.GetRequiredService<RentalDbContext>());
    }

    // Client qui ne suit pas les redirections (pour vérifier les 302).
    public HttpClient CreateNoRedirectClient()
        => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    // Base MongoDB de test (pour lire les documents bruts)
    public IMongoDatabase MongoDatabase => Services.GetRequiredService<IMongoDatabase>();

    protected override void Dispose(bool disposing)
    {
        // Suppression de la base MongoDB de test, si elle a été créée
        if (disposing)
        {
            try { Services.GetRequiredService<IMongoClient>().DropDatabase(MongoDatabaseName); }
            catch (Exception) { /* MongoDB indisponible : rien à nettoyer */ }
        }
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }
}
