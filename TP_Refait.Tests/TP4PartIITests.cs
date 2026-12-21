using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TP_Refait.Data;
using TP_Refait.Models;
using TP_Refait.Repositories;
using TP_Refait.Services;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace TP_Refait.Tests;

// TP4 partie II : Identity, rôles, autorisation, location par l'utilisateur connecté.
public class TP4PartIITests : IClassFixture<TestAppFactory>
{
    private readonly TestAppFactory _factory;
    private readonly ITestOutputHelper _output;

    public TP4PartIITests(TestAppFactory factory, ITestOutputHelper output)
    {
        _factory = factory;
        _output = output;
    }

    private static string NewEmail(string prefix = "client") => $"{prefix}-{Guid.NewGuid():N}@test.local";

    private int AddMovie(string name, bool available = true)
        => _factory.WithCatalog(db =>
        {
            var movie = new Movie { Name = name, GenreId = TestData.Action, IsAvailable = available };
            db.Movies.Add(movie);
            db.SaveChanges();
            return movie.Id;
        });

    private static Task<HttpResponseMessage> LouerAsync(HttpClient client, int movieId)
        => Http.PostFormAsync(client, "/Rental/MesLocations", $"/Rental/Louer/{movieId}", new Dictionary<string, string>());

    private ApplicationUser UserByEmail(string email)
        => _factory.WithIdentity(db => db.Users.AsNoTracking().Single(u => u.Email == email));

    // ---------------- II.1.7 : tables AspNet* et colonne City ----------------

    [Fact]
    public void II1_7_tables_AspNet_et_colonnes_City_CustomerId()
    {
        var tables = _factory.WithIdentity(db => db.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'table' AND name LIKE 'AspNet%' ORDER BY name")
            .ToList());
        var columns = _factory.WithIdentity(db => db.Database
            .SqlQueryRaw<string>("SELECT name || ' ' || type || CASE WHEN \"notnull\" = 1 THEN ' NOT NULL' ELSE ' NULL' END AS Value FROM pragma_table_info('AspNetUsers')")
            .ToList());
        _output.WriteLine("Tables : " + string.Join(", ", tables));
        _output.WriteLine("AspNetUsers : " + string.Join(", ", columns));

        Assert.Equal(new[] { "AspNetRoleClaims", "AspNetRoles", "AspNetUserClaims", "AspNetUserLogins",
                             "AspNetUserRoles", "AspNetUserTokens", "AspNetUsers" }, tables);
        Assert.Contains("City TEXT NULL", columns);
        Assert.Contains("CustomerId INTEGER NULL", columns);
    }

    // ---------------- II.1.6 : politique de mot de passe ----------------

    [Theory]
    [InlineData("abcdefgh", "Passwords must have at least one digit ('0'-'9').")]
    [InlineData("abcdefg1", "Passwords must have at least one uppercase ('A'-'Z').")]
    [InlineData("Abcde12", "The Password must be at least 6 and at max 100 characters long.|Passwords must be at least 8 characters.")]
    public async Task II1_6_politique_de_mot_de_passe(string password, string expected)
    {
        var client = _factory.CreateNoRedirectClient();
        var email = NewEmail();
        var response = await Http.RegisterAsync(client, email, password, "Sfax");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);     // formulaire réaffiché
        var html = Http.Decode(await response.Content.ReadAsStringAsync());
        Assert.Contains(expected.Split('|'), e => html.Contains(e));
        Assert.False(_factory.WithIdentity(db => db.Users.Any(u => u.Email == email)));
    }

    // ---------------- II.2 / III.3 : inscription -> utilisateur + client ----------------

    [Fact]
    public async Task II2_inscription_avec_ville_cree_utilisateur_et_client()
    {
        var email = NewEmail();
        var client = _factory.CreateNoRedirectClient();
        var response = await Http.RegisterAsync(client, email, Http.CustomerPassword, "Sousse");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);   // connecté puis redirigé vers "/"
        var user = UserByEmail(email);
        Assert.Equal("Sousse", user.City);
        Assert.NotNull(user.CustomerId);

        var customer = _factory.WithRental(db => db.Customers.AsNoTracking().Single(c => c.Id == user.CustomerId));
        Assert.Equal(email, customer.Name);          // nom = e-mail
        Assert.Equal(email, customer.Email);
        Assert.Equal(1, customer.MembershipTypeId);  // Standard

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(await users.IsInRoleAsync((await users.FindByEmailAsync(email))!, IdentitySeeder.CustomerRole));
    }

    // ---------------- Q8 : réparation paresseuse et idempotente ----------------

    [Fact]
    public async Task Q8_client_manquant_cree_a_la_premiere_action()
    {
        // Simule « 2e écriture échouée » : utilisateur sans CustomerId et sans Customer
        var email = NewEmail("q8");
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var result = await users.CreateAsync(new ApplicationUser { UserName = email, Email = email, City = "Bizerte" },
                                                 Http.CustomerPassword);
            Assert.True(result.Succeeded);
        }
        Assert.Null(UserByEmail(email).CustomerId);

        var client = _factory.CreateNoRedirectClient();
        await Http.LoginAsync(client, email, Http.CustomerPassword);
        var response = await client.GetAsync("/Rental/MesLocations");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var customerId = UserByEmail(email).CustomerId;
        Assert.NotNull(customerId);
        Assert.Single(_factory.WithRental(db => db.Customers.Where(c => c.Email == email).ToList()));
    }

    [Fact]
    public async Task Q8_client_cree_mais_lien_non_enregistre_pas_de_doublon()
    {
        // Simule « Customer créé, mais UpdateAsync(user) échoué » : le Customer existe, CustomerId est null
        var email = NewEmail("q8b");
        var existingId = _factory.WithRental(db =>
        {
            var c = new Customer { Name = email, Email = email, MembershipTypeId = 1 };
            db.Customers.Add(c);
            db.SaveChanges();
            return c.Id;
        });
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = email, Email = email };
            Assert.True((await users.CreateAsync(user, Http.CustomerPassword)).Succeeded);

            var id = await scope.ServiceProvider.GetRequiredService<IUserCustomerService>().EnsureCustomerAsync(user);
            Assert.Equal(existingId, id);
        }
        Assert.Equal(existingId, UserByEmail(email).CustomerId);
        Assert.Single(_factory.WithRental(db => db.Customers.Where(c => c.Email == email).ToList()));
    }

    // ---------------- II.3 : rôles et admin ----------------

    [Fact]
    public async Task II3_roles_et_admin_crees_au_demarrage()
    {
        using var scope = _factory.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        Assert.True(await roles.RoleExistsAsync("Admin"));
        Assert.True(await roles.RoleExistsAsync("Customer"));
        var admin = await users.FindByEmailAsync(_factory.AdminEmail);
        Assert.NotNull(admin);
        Assert.True(await users.IsInRoleAsync(admin!, "Admin"));
        Assert.True(await users.CheckPasswordAsync(admin!, _factory.AdminPassword));   // mot de passe lu dans la configuration

        // Seed idempotent : le relancer ne crée rien de plus
        await IdentitySeeder.SeedAsync(_factory.Services);
        Assert.Single(users.Users.Where(u => u.Email == _factory.AdminEmail));
    }

    [Fact]
    public void II3_mot_de_passe_admin_absent_du_depot()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../TP_Refait"));
        foreach (var file in Directory.GetFiles(root, "appsettings*.json"))
            Assert.DoesNotContain("Password", File.ReadAllText(file));
    }

    // ---------------- II.4 / Q9 : autorisation ----------------

    public static TheoryData<string> AdminUrls => new()
    {
        "/Genre/Create", $"/Genre/Edit/{TestData.Drame}", $"/Genre/Delete/{TestData.Drame}",
        "/Movie/Create", "/Movie/Edit/1", "/Movie/Delete/1",
        "/UserManagement", "/Customer",
    };

    [Theory]
    [MemberData(nameof(AdminUrls))]
    public async Task Q9_Admin_anonyme_login_client_access_denied_admin_ok(string url)
    {
        var anonymous = await _factory.CreateNoRedirectClient().GetAsync(url);
        var customer = await _factory.CreateCustomerClient(NewEmail()).GetAsync(url);
        var admin = await _factory.CreateAdminClient().GetAsync(url);
        _output.WriteLine($"{url} anonyme : {(int)anonymous.StatusCode} {anonymous.Headers.Location}");
        _output.WriteLine($"{url} client  : {(int)customer.StatusCode} {customer.Headers.Location}");
        _output.WriteLine($"{url} admin   : {(int)admin.StatusCode}");

        var returnUrl = Uri.EscapeDataString(url);
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        Assert.Equal($"http://localhost/Identity/Account/Login?ReturnUrl={returnUrl}", anonymous.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.Redirect, customer.StatusCode);
        Assert.Equal($"http://localhost/Identity/Account/AccessDenied?ReturnUrl={returnUrl}", customer.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
    }

    [Fact]
    public async Task Q9_page_AccessDenied_repond_200()
    {
        var customer = _factory.CreateCustomerClient(NewEmail(), followRedirects: true);
        var response = await customer.GetAsync("/Genre/Create");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("/Identity/Account/AccessDenied", response.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.Contains("Access denied", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/Movie")]
    [InlineData("/Movie/Details/1")]
    [InlineData("/Genre")]
    public async Task II4_consultation_anonyme(string url)
        => Assert.Equal(HttpStatusCode.OK, (await _factory.CreateNoRedirectClient().GetAsync(url)).StatusCode);

    [Fact]
    public async Task II4_Louer_et_MesLocations_authentifie()
    {
        var anonymous = _factory.CreateNoRedirectClient();
        var get = await anonymous.GetAsync("/Rental/MesLocations");
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        Assert.StartsWith("http://localhost/Identity/Account/Login", get.Headers.Location!.ToString());

        var post = await Http.PostFormAsync(anonymous, "/Movie/Details/1", "/Rental/Louer/1", new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.StartsWith("http://localhost/Identity/Account/Login", post.Headers.Location!.ToString());
        Assert.True(_factory.WithCatalog(db => db.Movies.AsNoTracking().Single(m => m.Id == 1).IsAvailable));

        Assert.Equal(HttpStatusCode.OK, (await _factory.CreateCustomerClient(NewEmail()).GetAsync("/Rental/MesLocations")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _factory.CreateAdminClient().GetAsync("/Rental/MesLocations")).StatusCode);
    }

    [Fact]
    public async Task II4_UserManagement_emails_et_villes()
    {
        var email = NewEmail("liste");
        _factory.CreateCustomerClient(email, city: "Monastir");

        var html = Http.Decode(await _factory.CreateAdminClient().GetStringAsync("/UserManagement"));
        Assert.Contains($"<td>{email}</td>", html);
        Assert.Contains("<td>Monastir</td>", html);
        Assert.Contains($"<td>{_factory.AdminEmail}</td>", html);
    }

    // ---------------- II.5 : Louer, Mes locations ----------------

    [Fact]
    public async Task II5_Louer_puis_MesLocations_seulement_les_miennes()
    {
        var m1 = AddMovie("II5 Film A");
        var m2 = AddMovie("II5 Film B");
        var a = _factory.CreateCustomerClient(NewEmail());
        var b = _factory.CreateCustomerClient(NewEmail());

        var ra = await LouerAsync(a, m1);
        Assert.Equal(HttpStatusCode.Redirect, ra.StatusCode);
        Assert.Equal("/Rental/MesLocations", ra.Headers.Location?.OriginalString);
        await LouerAsync(b, m2);

        var htmlA = Http.Decode(await a.GetStringAsync("/Rental/MesLocations"));
        var htmlB = Http.Decode(await b.GetStringAsync("/Rental/MesLocations"));
        Assert.Contains("II5 Film A", htmlA);
        Assert.DoesNotContain("II5 Film B", htmlA);
        Assert.Contains("II5 Film B", htmlB);
        Assert.DoesNotContain("II5 Film A", htmlB);
    }

    [Fact]
    public async Task II5_film_inexistant_404()
        => Assert.Equal(HttpStatusCode.NotFound,
                        (await LouerAsync(_factory.CreateCustomerClient(NewEmail()), 99999)).StatusCode);

    // ---------------- Q10 : concurrence ----------------

    [Fact]
    public async Task Q10_deux_clients_au_meme_instant_une_seule_location()
    {
        var movieId = AddMovie("Q10 Film");
        var (c1, c2) = _factory.WithRental(db =>
        {
            var x = new Customer { Name = "Q10 un", MembershipTypeId = 1 };
            var y = new Customer { Name = "Q10 deux", MembershipTypeId = 1 };
            db.Customers.AddRange(x, y);
            db.SaveChanges();
            return (x.Id, y.Id);
        });

        // Deux requêtes HTTP = deux portées = deux DbContext.
        using var scope1 = _factory.Services.CreateScope();
        using var scope2 = _factory.Services.CreateScope();

        // t0 : la requête 2 a déjà lu le film (IsAvailable = true), mais n'a pas encore écrit...
        var seenBy2 = await scope2.ServiceProvider.GetRequiredService<IMovieRepository>().GetByIdAsync(movieId);
        Assert.True(seenBy2!.IsAvailable);

        // t1 : ...la requête 1 loue le film
        Assert.Null(await scope1.ServiceProvider.GetRequiredService<IRentalService>().RentAsync(movieId, c1));

        // t2 : la requête 2 continue avec sa lecture périmée -> UPDATE ... WHERE IsAvailable = 1 : 0 ligne
        var error = await scope2.ServiceProvider.GetRequiredService<IRentalService>().RentAsync(movieId, c2);
        _output.WriteLine(error);
        Assert.Equal("Ce film vient d'être loué par quelqu'un d'autre.", error);

        var rentals = _factory.WithRental(db => db.Rentals.Where(r => r.MovieId == movieId).ToList());
        Assert.Equal(c1, Assert.Single(rentals).CustomerId);
    }

    [Fact]
    public async Task Q10_ConcurrencyCheck_UPDATE_conditionnel_et_exception()
    {
        var movieId = AddMovie("Q10 brut");
        using var scope1 = _factory.Services.CreateScope();
        using var scope2 = _factory.Services.CreateScope();
        var db1 = scope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var db2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var m1 = await db1.Movies.SingleAsync(m => m.Id == movieId);
        var m2 = await db2.Movies.SingleAsync(m => m.Id == movieId);
        m1.IsAvailable = false;
        m2.IsAvailable = false;
        await db1.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db2.SaveChangesAsync());
        _output.WriteLine(ex.Message);
    }

    // ---------------- Q11 : IDOR ----------------

    [Fact]
    public async Task Q11_Details_location_d_un_autre_client_404()
    {
        var movieId = AddMovie("Q11 Film");
        var emailA = NewEmail("a");
        var a = _factory.CreateCustomerClient(emailA);
        var b = _factory.CreateCustomerClient(NewEmail("b"));
        await LouerAsync(a, movieId);

        var customerA = UserByEmail(emailA).CustomerId;
        var rentalId = _factory.WithRental(db => db.Rentals.Single(r => r.MovieId == movieId && r.CustomerId == customerA).Id);

        var own = await a.GetAsync($"/Rental/Details/{rentalId}");
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Contains("Q11 Film", Http.Decode(await own.Content.ReadAsStringAsync()));

        var other = await b.GetAsync($"/Rental/Details/{rentalId}");    // B change l'identifiant dans l'URL
        _output.WriteLine($"B -> /Rental/Details/{rentalId} : {(int)other.StatusCode}");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.DoesNotContain("Q11 Film", await other.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync("/Rental/Details/99999")).StatusCode);
    }

    [Fact]
    public async Task Q11_service_controle_de_propriete()
    {
        var movieId = AddMovie("Q11 service");
        using var scope = _factory.Services.CreateScope();
        var rentals = scope.ServiceProvider.GetRequiredService<IRentalService>();
        Assert.Null(await rentals.RentAsync(movieId, 1));
        var rentalId = _factory.WithRental(db => db.Rentals.Single(r => r.MovieId == movieId).Id);

        Assert.NotNull(await rentals.GetRentalDetailsAsync(rentalId, 1));
        Assert.Null(await rentals.GetRentalDetailsAsync(rentalId, 2));
    }
}

// ---------------- III : scénario complet, une trace par ligne ----------------
// Une seule fabrique, tests exécutés dans l'ordre du tableau (les données s'enchaînent).
[TestCaseOrderer("TP_Refait.Tests.ByNameOrderer", "TP_Refait.Tests")]
public class TP4ScenarioTests : IClassFixture<TP4ScenarioTests.State>
{
    public class State : TestAppFactory
    {
        public string Email { get; } = $"scenario-{Guid.NewGuid():N}@test.local";
        public HttpClient? Customer { get; set; }
        public int MovieId { get; set; }
    }

    private readonly State _s;
    private readonly ITestOutputHelper _output;

    public TP4ScenarioTests(State state, ITestOutputHelper output)
    {
        _s = state;
        _output = output;
    }

    private void Trace(HttpResponseMessage r, string what)
        => _output.WriteLine($"{r.RequestMessage!.Method} {r.RequestMessage.RequestUri!.PathAndQuery} -> {(int)r.StatusCode} {r.StatusCode}"
                             + (r.Headers.Location != null ? $" Location: {r.Headers.Location}" : "") + $"   [{what}]");

    [Fact]
    public async Task S1_anonyme_catalogue_sans_lien_Mes_locations()
    {
        var r = await _s.CreateNoRedirectClient().GetAsync("/Movie");
        Trace(r, "catalogue");
        var html = Http.Decode(await r.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains(">Inception</a>", html);
        Assert.DoesNotContain("Mes locations", html);
    }

    [Fact]
    public async Task S2_anonyme_MesLocations_redirige_vers_connexion()
    {
        var r = await _s.CreateNoRedirectClient().GetAsync("/Rental/MesLocations");
        Trace(r, "redirection");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("http://localhost/Identity/Account/Login?ReturnUrl=%2FRental%2FMesLocations", r.Headers.Location!.ToString());
    }

    [Fact]
    public async Task S3_inscription_avec_ville_utilisateur_et_client_crees()
    {
        _s.Customer = _s.CreateNoRedirectClient();
        var r = await Http.RegisterAsync(_s.Customer, _s.Email, Http.CustomerPassword, "Nabeul");
        Trace(r, "inscription");
        var user = _s.WithIdentity(db => db.Users.Single(u => u.Email == _s.Email));
        var customer = _s.WithRental(db => db.Customers.Single(c => c.Id == user.CustomerId));
        _output.WriteLine($"AspNetUsers : Email={user.Email} City={user.City} CustomerId={user.CustomerId}");
        _output.WriteLine($"Customers   : Id={customer.Id} Name={customer.Name}");
        Assert.Equal("Nabeul", user.City);
        Assert.Equal(_s.Email, customer.Name);

        var home = Http.Decode(await _s.Customer.GetStringAsync("/Movie"));
        Assert.Contains("Mes locations", home);
    }

    [Fact]
    public async Task S4_client_loue_un_film_disponible()
    {
        _s.MovieId = _s.WithCatalog(db => db.Movies.Single(m => m.Name == "Gladiator").Id);
        var r = await Http.PostFormAsync(_s.Customer!, $"/Movie/Details/{_s.MovieId}", $"/Rental/Louer/{_s.MovieId}",
                                         new Dictionary<string, string>());
        Trace(r, "location");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Rental/MesLocations", r.Headers.Location?.OriginalString);

        var list = Http.Decode(await _s.Customer!.GetStringAsync("/Rental/MesLocations"));
        Assert.Contains("<td>Gladiator</td>", list);
        Assert.Contains("Location enregistrée.", list);
        Assert.False(_s.WithCatalog(db => db.Movies.AsNoTracking().Single(m => m.Id == _s.MovieId).IsAvailable));
        _output.WriteLine("Movies.IsAvailable(Gladiator) = false ; Rentals : 1 ligne");
    }

    [Fact]
    public async Task S5_meme_client_meme_film_refus_avec_message()
    {
        var r = await Http.PostFormAsync(_s.Customer!, "/Rental/MesLocations", $"/Rental/Louer/{_s.MovieId}",
                                         new Dictionary<string, string>());
        Trace(r, "2e location");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal($"/Movie/Details/{_s.MovieId}", r.Headers.Location?.OriginalString);

        var html = Http.Decode(await _s.Customer!.GetStringAsync($"/Movie/Details/{_s.MovieId}"));
        var message = Regex.Match(html, "<div class=\"alert alert-danger\" id=\"error\">(.*?)</div>").Groups[1].Value;
        _output.WriteLine("Message : " + message);
        Assert.Equal("Ce film est déjà loué.", message);
        Assert.Single(_s.WithRental(db => db.Rentals.Where(x => x.MovieId == _s.MovieId).ToList()));
    }

    [Fact]
    public async Task S6_client_Genre_Create_acces_refuse()
    {
        var r = await _s.Customer!.GetAsync("/Genre/Create");
        Trace(r, "accès refusé");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("http://localhost/Identity/Account/AccessDenied?ReturnUrl=%2FGenre%2FCreate", r.Headers.Location!.ToString());
    }

    [Fact]
    public async Task S7_admin_cree_un_genre()
    {
        var admin = _s.CreateAdminClient();
        var r = await Http.PostFormAsync(admin, "/Genre/Create", "/Genre/Create",
                                         new Dictionary<string, string> { ["Name"] = "Comédie" });
        Trace(r, "création");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Genre", r.Headers.Location?.OriginalString);
        Assert.Contains("Comédie", Http.Decode(await admin.GetStringAsync("/Genre")));
    }

    [Fact]
    public async Task S8_admin_liste_des_utilisateurs()
    {
        var r = await _s.CreateAdminClient().GetAsync("/UserManagement");
        Trace(r, "liste");
        var html = Http.Decode(await r.Content.ReadAsStringAsync());
        foreach (Match row in Regex.Matches(html, "<tr>\\s*<td>(.*?)</td>\\s*<td>(.*?)</td>", RegexOptions.Singleline))
            _output.WriteLine($"  {row.Groups[1].Value} | {row.Groups[2].Value}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains($"<td>{_s.Email}</td>", html);
        Assert.Contains("<td>Nabeul</td>", html);
    }
}

// Exécute les tests d'une classe dans l'ordre alphabétique de leur nom (S1, S2, ... S8).
public class ByNameOrderer : ITestCaseOrderer
{
    public IEnumerable<TTestCase> OrderTestCases<TTestCase>(IEnumerable<TTestCase> testCases) where TTestCase : ITestCase
        => testCases.OrderBy(t => t.TestMethod.Method.Name, StringComparer.Ordinal);
}
