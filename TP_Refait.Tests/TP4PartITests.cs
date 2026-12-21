using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TP_Refait.Data;
using TP_Refait.Models;
using TP_Refait.Repositories;
using TP_Refait.Services;
using Xunit.Abstractions;

namespace TP_Refait.Tests;

// ---------------------------------------------------------------------------------------------
// Données de la partie I : films 1..3 du seed (Inception SF, Gladiator Action, Interstellar SF)
// + 4 films ajoutés ; locations ajoutées dans la base de location.
// ---------------------------------------------------------------------------------------------
public class TP4AppFactory : TestAppFactory
{
    // Capture des commandes SQL exécutées (Q4 : compter les requêtes)
    public SqlCapture Sql { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureLogging(l => l.AddProvider(Sql));
    }

    protected override void Seed(ApplicationDbContext catalog)
    {
        catalog.Movies.AddRange(
            new Movie { Id = 4, Name = "Alien", GenreId = TestData.ScienceFiction },
            new Movie { Id = 5, Name = "Blade Runner", GenreId = TestData.ScienceFiction },
            new Movie { Id = 6, Name = "Dune", GenreId = TestData.ScienceFiction, IsAvailable = false },
            new Movie { Id = 7, Name = "Heat", GenreId = TestData.Action });
        catalog.SaveChanges();
    }

    protected override void SeedRental(RentalDbContext rental)
    {
        var d = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        rental.Rentals.AddRange(
            new Rental { MovieId = 1, CustomerId = 1, RentedAt = d },
            new Rental { MovieId = 2, CustomerId = 1, RentedAt = d.AddDays(1) },
            new Rental { MovieId = 1, CustomerId = 1, RentedAt = d.AddDays(2) },
            new Rental { MovieId = 6, CustomerId = 1, RentedAt = d.AddDays(3) },
            new Rental { MovieId = 1, CustomerId = 2, RentedAt = d.AddDays(4) });
        rental.SaveChanges();
    }

    public T WithService<TService, T>(Func<TService, Task<T>> action) where TService : notnull
    {
        using var scope = Services.CreateScope();
        return action(scope.ServiceProvider.GetRequiredService<TService>()).GetAwaiter().GetResult();
    }
}

// Enregistre le texte des commandes SQL exécutées par EF Core (événement CommandExecuted).
public class SqlCapture : ILoggerProvider
{
    public ConcurrentQueue<string> Commands { get; } = new();
    public bool Enabled { get; set; }

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);
    public void Dispose() { }

    private sealed class Logger(SqlCapture owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                                Func<TState, Exception?, string> formatter)
        {
            if (owner.Enabled && category == "Microsoft.EntityFrameworkCore.Database.Command"
                && eventId.Name == "Microsoft.EntityFrameworkCore.Database.Command.CommandExecuted")
                owner.Commands.Enqueue(formatter(state, exception));
        }
    }
}

public class TP4PartITests : IClassFixture<TP4AppFactory>
{
    private readonly TP4AppFactory _factory;
    private readonly ITestOutputHelper _output;

    public TP4PartITests(TP4AppFactory factory, ITestOutputHelper output)
    {
        _factory = factory;
        _output = output;
    }

    // ---------------- Q1 ----------------

    // La 1re version (constructeur GenericRepository(DbContext)) : le conteneur ne connaît pas DbContext.
    private class NaiveGenericRepository<T>(DbContext context) where T : class
    {
        public DbSet<T> Set { get; } = context.Set<T>();
    }

    [Fact]
    public void Q1_repository_qui_demande_DbContext_InvalidOperationException()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        services.AddDbContext<RentalDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        services.AddScoped(typeof(NaiveGenericRepository<>));
        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();

        var ex = Assert.Throws<InvalidOperationException>(
            () => scope.ServiceProvider.GetRequiredService<NaiveGenericRepository<Movie>>());
        _output.WriteLine(ex.Message);
        Assert.Contains("Unable to resolve service for type 'Microsoft.EntityFrameworkCore.DbContext'", ex.Message);
    }

    [Fact]
    public async Task Q1_corrige_le_repository_generique_choisit_le_bon_contexte()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;

        var genres = sp.GetRequiredService<IGenericRepository<Genre>>();
        var customers = sp.GetRequiredService<IGenericRepository<Customer>>();

        Assert.Equal(3, (await genres.GetAllAsync()).Count);                          // CinemaDb
        Assert.Equal(2, (await customers.GetAllAsync()).Count);                       // RentalDb
        Assert.Single(await customers.FindAsync(c => c.Name.StartsWith("Amal")));
    }

    // ---------------- I.3 ----------------

    [Fact]
    public async Task I3_MovieRepository_GetAvailable_et_GetByGenre_avec_Genre_charge()
    {
        using var scope = _factory.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IMovieRepository>();

        var available = await repo.GetAvailableAsync();
        Assert.DoesNotContain(available, m => m.Name == "Dune");
        Assert.All(available, m => Assert.NotNull(m.Genre));          // eager loading

        var action = await repo.GetByGenreAsync(TestData.Action);
        Assert.Equal(new[] { "Gladiator", "Heat" }, action.Select(m => m.Name).OrderBy(n => n));
        Assert.All(action, m => Assert.Equal("Action", m.Genre!.Name));
    }

    // ---------------- I.4 ----------------

    [Fact]
    public void I4_1_films_du_genre_choisi_insensible_a_la_casse()
    {
        var films = _factory.WithService<IMovieService, List<Movie>>(s => s.GetByGenreNameAsync("science-FICTION"));
        Assert.Equal(new[] { "Alien", "Blade Runner", "Dune", "Inception", "Interstellar" }, films.Select(f => f.Name));
    }

    [Fact]
    public void I4_2_tous_les_films_par_nom_puis_genre()
    {
        var films = _factory.WithService<IMovieService, List<Movie>>(s => s.GetAllOrderedByNameThenGenreAsync());
        Assert.Equal(films.Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal), films.Select(f => f.Name));
        Assert.Equal(7, films.Count);
    }

    [Fact]
    public void I4_3_films_par_GenreId()
    {
        var films = _factory.WithService<IMovieService, List<Movie>>(s => s.GetByGenreIdAsync(TestData.Action));
        Assert.Equal(new[] { "Gladiator", "Heat" }, films.Select(f => f.Name));
    }

    [Fact]
    public void I4_4_disponibles_d_un_genre_tri_et_pagination()
    {
        // SF disponibles : Alien, Blade Runner, Inception, Interstellar (Dune est louée)
        var p1 = _factory.WithService<IMovieService, ViewModels.PagedResult<Movie>>(
            s => s.GetAvailableByGenreAsync(TestData.ScienceFiction, null, 1, 3));
        var p2 = _factory.WithService<IMovieService, ViewModels.PagedResult<Movie>>(
            s => s.GetAvailableByGenreAsync(TestData.ScienceFiction, null, 2, 3));
        var desc = _factory.WithService<IMovieService, ViewModels.PagedResult<Movie>>(
            s => s.GetAvailableByGenreAsync(TestData.ScienceFiction, "name_desc", 1, 2));

        Assert.Equal(new[] { "Alien", "Blade Runner", "Inception" }, p1.Items.Select(m => m.Name));
        Assert.Equal(new[] { "Interstellar" }, p2.Items.Select(m => m.Name));
        Assert.Equal(4, p1.TotalItems);
        Assert.Equal(2, p1.TotalPages);
        Assert.Equal(new[] { "Interstellar", "Inception" }, desc.Items.Select(m => m.Name));

        // La version « ToList() trop tôt » donne le même résultat... mais pas le même SQL
        var early = _factory.WithService<IMovieService, ViewModels.PagedResult<Movie>>(
            s => s.GetAvailableByGenreTooEarlyAsync(TestData.ScienceFiction, null, 2, 3));
        Assert.Equal(new[] { "Interstellar" }, early.Items.Select(m => m.Name));
    }

    [Fact]
    public void I4_4_SQL_ToQueryString_pagination_en_base_vs_ToList_trop_tot()
    {
        using var scope = _factory.Services.CreateScope();
        var s = scope.ServiceProvider.GetRequiredService<IMovieService>();

        var good = s.GetAvailableByGenreSql(TestData.ScienceFiction, "name_desc", 3, 2);
        var early = s.GetAvailableByGenreTooEarlySql(TestData.ScienceFiction);
        _output.WriteLine("=== Différée (IQueryable jusqu'au bout) ===\n" + good);
        _output.WriteLine("=== ToList() trop tôt ===\n" + early);

        Assert.Contains("ORDER BY \"m\".\"Name\" DESC", good);
        Assert.Contains("LIMIT @", good);      // Take(pageSize)
        Assert.Contains("OFFSET @", good);     // Skip((page-1)*pageSize)
        Assert.DoesNotContain("ORDER BY", early);
        Assert.DoesNotContain("LIMIT", early);
        Assert.DoesNotContain("OFFSET", early);
        Assert.Contains("\"m\".\"IsAvailable\"", early);
    }

    // ---------------- I.5 ----------------

    [Fact]
    public void I5_5_projection_MovieListItemVm()
    {
        var list = _factory.WithService<IMovieService, List<ViewModels.MovieListItemVm>>(s => s.GetMovieListAsync());
        var dune = Assert.Single(list, m => m.Name == "Dune");
        Assert.Equal("Science-fiction", dune.GenreName);
        Assert.False(dune.IsAvailable);
    }

    [Fact]
    public void I5_6_nombre_de_films_par_genre_genres_vides_compris()
    {
        var counts = _factory.WithService<IMovieService, List<ViewModels.GenreCountVm>>(s => s.GetMovieCountByGenreAsync());
        Assert.Equal(new[] { ("Science-fiction", 5), ("Action", 2), ("Drame", 0) },
                     counts.Select(c => (c.GenreName, c.MovieCount)));
    }

    [Theory]
    [InlineData("BLADE", null, false, new[] { "Blade Runner" })]
    [InlineData("IN", null, false, new[] { "Inception", "Interstellar" })]
    [InlineData(null, "3f2b8c4e-5a1d-4e7b-9c60-1d2e3f4a5b6c", true, new[] { "Alien", "Blade Runner", "Inception", "Interstellar" })]
    [InlineData("u", "3f2b8c4e-5a1d-4e7b-9c60-1d2e3f4a5b6c", false, new[] { "Blade Runner", "Dune" })]
    [InlineData("u", "3f2b8c4e-5a1d-4e7b-9c60-1d2e3f4a5b6c", true, new[] { "Blade Runner" })]
    [InlineData(null, null, false, new[] { "Alien", "Blade Runner", "Dune", "Gladiator", "Heat", "Inception", "Interstellar" })]
    public void I5_7_recherche_filtres_optionnels(string? keyword, string? genre, bool onlyAvailable, string[] expected)
    {
        Guid? genreId = genre == null ? null : Guid.Parse(genre);
        var films = _factory.WithService<IMovieService, List<Movie>>(s => s.SearchAsync(keyword, genreId, onlyAvailable));
        Assert.Equal(expected, films.Select(f => f.Name));
    }

    [Fact]
    public void I5_8_CanDeleteGenre_seulement_sans_film()
    {
        Assert.True(_factory.WithService<IGenreService, bool>(s => s.CanDeleteGenreAsync(TestData.Drame)));
        Assert.False(_factory.WithService<IGenreService, bool>(s => s.CanDeleteGenreAsync(TestData.Action)));
        Assert.False(_factory.WithService<IGenreService, bool>(s => s.CanDeleteGenreAsync(Guid.NewGuid()))); // inexistant
    }

    [Fact]
    public void I5_9_n_dernieres_locations()
    {
        var last = _factory.WithService<IRentalService, List<ViewModels.RentalHistoryItemVm>>(s => s.GetLastRentalsAsync(1, 2));
        Assert.Equal(new[] { "Dune", "Inception" }, last.Select(r => r.MovieName));
        Assert.True(last[0].RentedAt > last[1].RentedAt);
    }

    [Fact]
    public void I5_10_films_les_plus_loues()
    {
        var top = _factory.WithService<IRentalService, List<ViewModels.MostRentedMovieVm>>(s => s.GetMostRentedMoviesAsync(2));
        Assert.Equal(new[] { ("Inception", 3), ("Gladiator", 1) }, top.Select(t => (t.MovieName, t.RentalCount)));
    }

    [Fact]
    public void I5_11_films_jamais_loues()
    {
        var never = _factory.WithService<IRentalService, List<Movie>>(s => s.GetNeverRentedMoviesAsync());
        Assert.Equal(new[] { "Alien", "Blade Runner", "Heat", "Interstellar" }, never.Select(m => m.Name));
    }

    [Fact]
    public void I5_12_moyenne_des_locations_par_client()
    {
        // 5 locations / 2 clients
        var avg = _factory.WithService<IRentalService, double>(s => s.GetAverageRentalsPerCustomerAsync());
        Assert.Equal(2.5, avg, 3);
    }

    // ---------------- I.6 / Q4 ----------------

    [Fact]
    public async Task I6_Q4_historique_titres_et_dates_en_deux_requetes()
    {
        using var scope = _factory.Services.CreateScope();
        var s = scope.ServiceProvider.GetRequiredService<IRentalService>();

        while (_factory.Sql.Commands.TryDequeue(out _)) { }
        _factory.Sql.Enabled = true;
        var history = await s.GetRentalHistoryAsync(1);
        _factory.Sql.Enabled = false;

        Assert.Equal(new[] { "Dune", "Inception", "Gladiator", "Inception" }, history.Select(h => h.MovieName));
        Assert.All(history, h => Assert.NotEqual(default, h.RentedAt));

        var commands = _factory.Sql.Commands.ToList();
        foreach (var c in commands) _output.WriteLine(c + "\n");
        // 4 locations, 3 films distincts : toujours 2 requêtes (et non 1 + 4 = N+1)
        Assert.Equal(2, commands.Count);
        Assert.Contains("\"Rentals\"", commands[0]);
        Assert.Contains("FROM \"Movies\"", commands[1]);
    }
}

// ---------------- Q5 : MovieService en Singleton ----------------

public class SingletonMovieServiceFactory(string environment) : TestAppFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment(environment);
        // Le dernier enregistrement l'emporte : MovieService devient Singleton
        builder.ConfigureTestServices(s => s.AddSingleton<IMovieService, MovieService>());
    }
}

public class TP4Q5LifetimeTests(ITestOutputHelper output)
{
    [Fact]
    public void Q5_Development_validation_des_scopes_refuse_le_demarrage()
    {
        using var factory = new SingletonMovieServiceFactory("Development");
        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        var message = ex is AggregateException agg ? string.Join("\n", agg.InnerExceptions.Select(e => e.Message)) : ex.Message;
        output.WriteLine(message);
        Assert.Contains("Cannot consume scoped service 'TP_Refait.Repositories.IMovieRepository' from singleton 'TP_Refait.Services.IMovieService'", message);
    }

    [Fact]
    public async Task Q5_Production_dependance_captive_meme_DbContext_pour_toutes_les_requetes()
    {
        using var factory = new SingletonMovieServiceFactory("Production");
        factory.CreateClient();

        IMovieService s1, s2;
        using (var scope1 = factory.Services.CreateScope()) s1 = scope1.ServiceProvider.GetRequiredService<IMovieService>();
        using (var scope2 = factory.Services.CreateScope()) s2 = scope2.ServiceProvider.GetRequiredService<IMovieService>();
        Assert.Same(s1, s2);                    // une seule instance pour toute l'application...

        // ...donc un seul DbContext capturé : son change tracker garde la 1re version de l'entité.
        Assert.Equal("Inception", (await s1.GetByIdAsync(1))!.Name);
        factory.WithCatalog(db => db.Database.ExecuteSqlRaw("UPDATE \"Movies\" SET \"Name\" = 'Inception (modifié)' WHERE \"Id\" = 1"));
        Assert.Equal("Inception (modifié)", factory.WithCatalog(db => db.Movies.AsNoTracking().Single(m => m.Id == 1).Name));
        Assert.Equal("Inception", (await s2.GetByIdAsync(1))!.Name);   // donnée périmée
    }
}

// Q4 : un join LINQ entre deux contextes n'est pas traduisible en un seul SQL
public class TP4Q4JoinTests(TP4AppFactory factory, ITestOutputHelper output) : IClassFixture<TP4AppFactory>
{
    [Fact]
    public void Q4_join_entre_deux_DbContext_refuse_par_EF()
    {
        using var scope = factory.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rental = scope.ServiceProvider.GetRequiredService<RentalDbContext>();

        var query = rental.Rentals.Join(catalog.Movies, r => r.MovieId, m => m.Id,
                                        (r, m) => new { m.Name, r.RentedAt });

        var ex = Assert.Throws<InvalidOperationException>(() => query.ToList());
        output.WriteLine(ex.Message);
        Assert.Contains("multiple context instances", ex.Message);
    }
}
