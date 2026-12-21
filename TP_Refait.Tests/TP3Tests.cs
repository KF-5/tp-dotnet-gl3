using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MongoDB.Bson;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using TP_Refait.Models;

namespace TP_Refait.Tests;

// TP3-2 : clients (Include / Select, création valide et invalide)
public class TP3CustomerTests : IClassFixture<TestAppFactory>
{
    private readonly TestAppFactory _factory;
    private readonly HttpClient _client;

    public TP3CustomerTests(TestAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateAdminClient();   // TP4 : clients réservés au rôle Admin
    }

    private static string Sql(string html)
        => Http.Decode(Regex.Match(html, "<pre id=\"sql\">(.*?)</pre>", RegexOptions.Singleline).Groups[1].Value);

    [Theory]
    [InlineData("/Customer")]               // méthode 1 : Include
    [InlineData("/Customer/IndexSelect")]   // méthode 2 : Select
    public async Task Liste_des_clients_avec_type_et_remise(string url)
    {
        var html = Http.Decode(await _client.GetStringAsync(url));
        Assert.Contains("<td>Amal Ben Salah</td>", html);
        Assert.Contains("<td>amal@example.com</td>", html);
        Assert.Contains("<td>Premium</td>", html);
        Assert.Contains("<td>10 %</td>", html);
        Assert.Contains("<td>Youssef Trabelsi</td>", html);
        Assert.Contains("<td>Standard</td>", html);
        Assert.Contains("<td>0 %</td>", html);
        // Tri par nom : Amal avant Youssef
        Assert.True(html.IndexOf("Amal Ben Salah", StringComparison.Ordinal)
                    < html.IndexOf("Youssef Trabelsi", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SQL_Include_charge_toutes_les_colonnes_Select_seulement_les_utiles()
    {
        var include = Sql(await _client.GetStringAsync("/Customer"));
        var select = Sql(await _client.GetStringAsync("/Customer/IndexSelect"));

        Assert.Contains("INNER JOIN \"MembershipTypes\"", include);
        Assert.Contains("INNER JOIN \"MembershipTypes\"", select);
        // Include : toutes les colonnes des deux tables (clés comprises)
        Assert.Contains("\"c\".\"MembershipTypeId\"", include);
        Assert.Contains("\"m\".\"Id\"", include);
        // Select : seulement Name, Email, Name du type, DiscountPercent
        Assert.DoesNotContain("\"c\".\"MembershipTypeId\"", select.Split("FROM")[0]);
        Assert.DoesNotContain("\"m\".\"Id\"", select.Split("FROM")[0]);
        Assert.Contains("\"m\".\"DiscountPercent\"", select);
    }

    [Fact]
    public async Task Create_GET_propose_les_types_d_abonnement()
    {
        var html = await _client.GetStringAsync("/Customer/Create");
        Assert.Contains("<option value=\"1\">Standard</option>", html);
        Assert.Contains("<option value=\"2\">Premium</option>", html);
        Assert.Contains("<option value=\"3\">Gold</option>", html);
        Assert.Contains("Type d'abonnement", html);   // texte statique de la vue (non encodé)
    }

    [Fact]
    public async Task Create_valide_ajoute_le_client()
    {
        var response = await Http.PostFormAsync(_client, "/Customer/Create", "/Customer/Create",
            new Dictionary<string, string>
            {
                ["Name"] = "Nour Haddad", ["Email"] = "nour@example.com", ["MembershipTypeId"] = "3"
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Customer", response.Headers.Location?.OriginalString);

        var c = _factory.WithRental(db => db.Customers.Include(x => x.MembershipType)
                                                      .Single(x => x.Name == "Nour Haddad"));
        Assert.Equal("Gold", c.MembershipType!.Name);
        Assert.Contains("<td>Nour Haddad</td>", await _client.GetStringAsync("/Customer"));
    }

    [Fact]
    public async Task Create_invalide_affiche_les_erreurs_de_validation()
    {
        var response = await Http.PostFormAsync(_client, "/Customer/Create", "/Customer/Create",
            new Dictionary<string, string>
            {
                ["Name"] = "", ["Email"] = "pas-un-email", ["MembershipTypeId"] = "1"
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = Http.Decode(await response.Content.ReadAsStringAsync());
        // Liste ViewBag.Errors (code de l'énoncé)
        Assert.Contains("<li>The Name field is required.</li>", html);
        Assert.Contains("<li>The Email field is not a valid e-mail address.</li>", html);
        // La liste déroulante est rechargée
        Assert.Contains("<option selected=\"selected\" value=\"1\">Standard</option>", html);
        Assert.False(_factory.WithRental(db => db.Customers.Any(c => c.Email == "pas-un-email")));
    }

    [Fact]
    public async Task Create_erreur_de_liaison_texte_dans_un_champ_numerique()
    {
        var response = await Http.PostFormAsync(_client, "/Customer/Create", "/Customer/Create",
            new Dictionary<string, string> { ["Name"] = "Test", ["MembershipTypeId"] = "abc" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = Http.Decode(await response.Content.ReadAsStringAsync());
        Assert.Contains("<li>The value 'abc' is not valid for MembershipTypeId.</li>", html);
    }
}

// TP3-4 : ajout d'un film (validation en français) et location sur deux bases
// TP4 : Create est réservé à l'admin ; la location se fait par POST /Rental/Louer/{movieId} avec
// l'utilisateur connecté (l'ancienne action POST /Movie/Rent/{id}?customerId=... n'existe plus).
public class TP3MovieRentalTests : IClassFixture<TestAppFactory>
{
    private readonly TestAppFactory _factory;
    private readonly HttpClient _client;     // admin

    public TP3MovieRentalTests(TestAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateAdminClient();
    }

    private int AddMovie(string name)
        => _factory.WithCatalog(db =>
        {
            var movie = new Movie { Name = name, GenreId = TestData.Action };
            db.Movies.Add(movie);
            db.SaveChanges();
            return movie.Id;
        });

    private static string NewEmail() => $"client-{Guid.NewGuid():N}@test.local";

    // Jeton anti-falsification pris sur Mes locations (formulaire de déconnexion du menu ; pas de MongoDB)
    private static Task<HttpResponseMessage> RentAsync(HttpClient client, int movieId)
        => Http.PostFormAsync(client, "/Rental/MesLocations", $"/Rental/Louer/{movieId}",
            new Dictionary<string, string>());

    private int CustomerIdOf(string email)
        => _factory.WithIdentity(db => db.Users.Single(u => u.Email == email).CustomerId!.Value);

    [Fact]
    public void Seed_du_catalogue_genres_json_et_films()
    {
        var genres = _factory.WithCatalog(db => db.Genres.OrderBy(g => g.Name).Select(g => g.Name).ToList());
        Assert.Equal(new[] { "Action", "Drame", "Science-fiction" }, genres);

        var movies = _factory.WithCatalog(db => db.Movies.Include(m => m.Genre)
                                                  .Where(m => m.Id <= 3).OrderBy(m => m.Id).ToList());
        Assert.Equal("Inception", movies[0].Name);
        Assert.Equal("Science-fiction", movies[0].Genre!.Name);
        Assert.Equal("Gladiator", movies[1].Name);
        Assert.Equal("Action", movies[1].Genre!.Name);
        Assert.Equal("Interstellar", movies[2].Name);
        Assert.All(movies, m => Assert.True(m.IsAvailable));
    }

    [Theory]
    [InlineData("", "Le nom du film est obligatoire.")]
    [InlineData("A", "Le nom du film doit contenir entre 2 et 100 caractères.")]
    public async Task Create_film_invalide_messages_en_francais(string name, string message)
    {
        var response = await Http.PostFormAsync(_client, "/Movie/Create", "/Movie/Create",
            new Dictionary<string, string> { ["Name"] = name, ["GenreId"] = TestData.Drame.ToString() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(message, Http.Decode(await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Create_film_nom_trop_long_refuse()
    {
        var response = await Http.PostFormAsync(_client, "/Movie/Create", "/Movie/Create",
            new Dictionary<string, string> { ["Name"] = new string('x', 101), ["GenreId"] = TestData.Drame.ToString() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Le nom du film doit contenir entre 2 et 100 caractères.",
                        Http.Decode(await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Create_film_valide_IsAvailable_true_et_nom_du_genre_dans_la_liste()
    {
        // IsAvailable=false envoyé par un client malveillant : ignoré ([Bind]) et forcé à true
        var response = await Http.PostFormAsync(_client, "/Movie/Create", "/Movie/Create",
            new Dictionary<string, string>
            {
                ["Name"] = "Dune", ["GenreId"] = TestData.ScienceFiction.ToString(), ["IsAvailable"] = "false"
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Movie", response.Headers.Location?.OriginalString);
        var movie = _factory.WithCatalog(db => db.Movies.Single(m => m.Name == "Dune"));
        Assert.True(movie.IsAvailable);

        var html = Http.Decode(await _client.GetStringAsync("/Movie?pageSize=100"));
        var row = Regex.Matches(html, "<tr>(.*?)</tr>", RegexOptions.Singleline)
                       .Select(m => m.Groups[1].Value).Single(r => r.Contains(">Dune</a>"));
        Assert.Contains("<td>Science-fiction</td>", row);
        Assert.DoesNotContain(TestData.ScienceFiction.ToString(), row);
    }

    [Fact]
    public async Task Location_modifie_les_deux_bases_et_refuse_une_2e_location()
    {
        var id = AddMovie("Film à louer");
        var emailA = NewEmail();
        var clientA = _factory.CreateCustomerClient(emailA);

        // 1re location : OK, redirection vers Mes locations
        var first = await RentAsync(clientA, id);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal("/Rental/MesLocations", first.Headers.Location?.OriginalString);

        Assert.False(_factory.WithCatalog(db => db.Movies.AsNoTracking().Single(m => m.Id == id).IsAvailable));
        var rentals = _factory.WithRental(db => db.Rentals.AsNoTracking().Where(r => r.MovieId == id).ToList());
        var rental = Assert.Single(rentals);
        Assert.Equal(CustomerIdOf(emailA), rental.CustomerId);
        Assert.True((DateTime.UtcNow - rental.RentedAt).Duration() < TimeSpan.FromMinutes(1));

        // 2e location du même film par un autre client : refusée, pas de nouvelle ligne Rental
        var second = await RentAsync(_factory.CreateCustomerClient(NewEmail()), id);
        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);
        Assert.Equal($"/Movie/Details/{id}", second.Headers.Location?.OriginalString);
        Assert.Single(_factory.WithRental(db => db.Rentals.Where(r => r.MovieId == id).ToList()));
    }

    [Fact]
    public async Task Location_client_inconnu_refusee_film_reste_disponible()
    {
        // Plus atteignable par HTTP (le client est celui de l'utilisateur connecté) : test du service.
        var id = AddMovie("Film client inconnu");
        using var scope = _factory.Services.CreateScope();
        var error = await scope.ServiceProvider.GetRequiredService<Services.IRentalService>().RentAsync(id, 999);

        Assert.Equal("Client introuvable.", error);
        Assert.True(_factory.WithCatalog(db => db.Movies.AsNoTracking().Single(m => m.Id == id).IsAvailable));
        Assert.Empty(_factory.WithRental(db => db.Rentals.Where(r => r.MovieId == id).ToList()));
    }

    [Fact]
    public async Task Location_sans_jeton_refusee()
    {
        var id = AddMovie("Film sans jeton");
        var client = _factory.CreateCustomerClient(NewEmail());
        var response = await client.PostAsync($"/Rental/Louer/{id}", new FormUrlEncodedContent(new Dictionary<string, string>()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(_factory.WithCatalog(db => db.Movies.AsNoTracking().Single(m => m.Id == id).IsAvailable));
    }

    // --- Vue Details (elle lit aussi les avis dans MongoDB) ---

    [Fact]
    public async Task Details_bouton_Louer_seulement_si_disponible_et_message_d_erreur()
    {
        var id = AddMovie("Film Details");
        var client = _factory.CreateCustomerClient(NewEmail());

        // Anonyme : pas de bouton, invitation à se connecter
        var anonymous = Http.Decode(await _factory.CreateClient().GetStringAsync($"/Movie/Details/{id}"));
        Assert.DoesNotContain(">Louer</button>", anonymous);
        Assert.Contains("pour louer ce film", anonymous);

        var before = Http.Decode(await client.GetStringAsync($"/Movie/Details/{id}"));
        Assert.Contains(">Louer</button>", before);
        Assert.Contains($"action=\"/Rental/Louer/{id}\"", before);

        await RentAsync(client, id);
        var after = Http.Decode(await client.GetStringAsync($"/Movie/Details/{id}"));
        Assert.DoesNotContain(">Louer</button>", after);
        Assert.Contains("<dd>Non</dd>", after);

        // 2e location : le message d'erreur du service est affiché sur Details
        await RentAsync(client, id);
        var withError = Http.Decode(await client.GetStringAsync($"/Movie/Details/{id}"));
        Assert.Contains("Ce film est déjà loué.", withError);
    }
}

// TP3-5 : avis MongoDB
public class TP3ReviewTests : IClassFixture<TestAppFactory>
{
    private readonly TestAppFactory _factory;
    private readonly HttpClient _client;

    public TP3ReviewTests(TestAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateNoRedirectClient();
    }

    private int AddMovie(string name)
        => _factory.WithCatalog(db =>
        {
            var movie = new Movie { Name = name, GenreId = TestData.Drame };
            db.Movies.Add(movie);
            db.SaveChanges();
            return movie.Id;
        });

    // Envoie le formulaire « Donner un avis » de la page Details (jeton pris dans cette page)
    private Task<HttpResponseMessage> PostReviewAsync(int movieId, Dictionary<string, string> fields)
        => Http.PostFormAsync(_client, $"/Movie/Details/{movieId}", $"/Movie/AddReview/{movieId}", fields);

    private List<BsonDocument> RawReviews(int movieId)
        => _factory.MongoDatabase.GetCollection<BsonDocument>("reviews")
                   .Find(new BsonDocument("MovieId", movieId)).ToList();

    [Fact]
    public async Task Details_affiche_le_formulaire_Donner_un_avis()
    {
        var id = AddMovie("Film sans avis");
        var html = Http.Decode(await _client.GetStringAsync($"/Movie/Details/{id}"));
        Assert.Contains("Donner un avis", html);
        Assert.Contains($"action=\"/Movie/AddReview/{id}\"", html);
        Assert.Contains("Aucun avis pour ce film.", html);
        Assert.Contains("Pas encore de note", html);
    }

    [Fact]
    public async Task Avis_insere_affiche_sur_Details_avec_moyenne()
    {
        var id = AddMovie("Film avec avis");

        var r1 = await PostReviewAsync(id, new Dictionary<string, string>
        {
            ["rating"] = "4", ["comment"] = "Très beau film", ["tags"] = "culte, drame",
            ["spoiler"] = "true", ["language"] = "fr"
        });
        // Redirection vers la page Details DU MÊME film (bug de la version 1 : avis invisibles)
        Assert.Equal(HttpStatusCode.Redirect, r1.StatusCode);
        Assert.Equal($"/Movie/Details/{id}", r1.Headers.Location?.OriginalString);

        await PostReviewAsync(id, new Dictionary<string, string> { ["rating"] = "5" });

        var html = Http.Decode(await _client.GetStringAsync($"/Movie/Details/{id}"));
        Assert.Contains("Avis (2)", html);
        Assert.Contains("Très beau film", html);
        Assert.Contains("culte, drame", html);
        Assert.Contains(">spoiler</span>", html);
        Assert.Contains(">fr</span>", html);
        Assert.Contains("<strong>4 / 5</strong>", html);
        Assert.Contains("<strong>5 / 5</strong>", html);
        Assert.Contains("<dd id=\"average\">4.5 / 5</dd>", html);   // (4 + 5) / 2
    }

    [Fact]
    public async Task Moyenne_correcte_et_avis_limites_au_film()
    {
        var a = AddMovie("Film A");
        var b = AddMovie("Film B");
        foreach (var rating in new[] { 1, 2, 2 })
            await PostReviewAsync(a, new Dictionary<string, string> { ["rating"] = rating.ToString() });
        await PostReviewAsync(b, new Dictionary<string, string> { ["rating"] = "5", ["comment"] = "Avis du film B" });

        var htmlA = Http.Decode(await _client.GetStringAsync($"/Movie/Details/{a}"));
        Assert.Contains("Avis (3)", htmlA);
        Assert.Contains("<dd id=\"average\">1.7 / 5</dd>", htmlA);   // 5 / 3 = 1.67
        Assert.DoesNotContain("Avis du film B", htmlA);

        var htmlB = Http.Decode(await _client.GetStringAsync($"/Movie/Details/{b}"));
        Assert.Contains("Avis (1)", htmlB);
        Assert.Contains("<dd id=\"average\">5.0 / 5</dd>", htmlB);
    }

    [Fact]
    public async Task Champs_optionnels_absents_du_document()
    {
        var id = AddMovie("Film documents");
        await PostReviewAsync(id, new Dictionary<string, string>
        {
            ["rating"] = "3", ["comment"] = "", ["tags"] = "", ["language"] = ""
        });
        await PostReviewAsync(id, new Dictionary<string, string>
        {
            ["rating"] = "4", ["comment"] = "Complet", ["tags"] = "a,b", ["spoiler"] = "true", ["language"] = "en"
        });

        var docs = RawReviews(id);
        Assert.Equal(2, docs.Count);

        var minimal = docs.Single(d => d["Rating"] == 3);
        Assert.Equal(new[] { "_id", "MovieId", "Rating", "CreatedAt" }, minimal.Names.ToArray());

        var full = docs.Single(d => d["Rating"] == 4);
        Assert.Equal("Complet", full["Comment"].AsString);
        Assert.Equal(new[] { "a", "b" }, full["Tags"].AsBsonArray.Select(t => t.AsString).ToArray());
        Assert.True(full["Spoiler"].AsBoolean);
        Assert.Equal("en", full["Language"].AsString);
        Assert.Equal(BsonType.ObjectId, full["_id"].BsonType);
    }

    [Fact]
    public async Task Note_invalide_refusee()
    {
        var id = AddMovie("Film note invalide");
        var response = await PostReviewAsync(id, new Dictionary<string, string> { ["rating"] = "9" });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Empty(RawReviews(id));
        var html = Http.Decode(await _client.GetStringAsync($"/Movie/Details/{id}"));
        Assert.Contains("La note doit être comprise entre 1 et 5.", html);
    }

    [Fact]
    public async Task Avis_film_inexistant_404()
    {
        var id = AddMovie("Film pour jeton");
        var response = await PostReviewAsync(id, new Dictionary<string, string> { ["rating"] = "4" });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var token = await Http.GetTokenAsync(_client, $"/Movie/Details/{id}");   // TP4 : /Movie/Create est réservé à l'admin
        var notFound = await _client.PostAsync("/Movie/AddReview/99999", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["rating"] = "4", ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
    }
}
