using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TP_Refait.Data;
using TP_Refait.Models;

namespace TP_Refait.Tests;

// TP2 : CRUD complet de Movie, Genre (Index + Create), jeton anti-falsification, nom du genre.
public class TP2CrudTests : IClassFixture<TestAppFactory>
{
    private readonly TestAppFactory _factory;
    private readonly HttpClient _client;

    public TP2CrudTests(TestAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateAdminClient();   // TP4 : CRUD réservé au rôle Admin
    }

    private int AddMovie(string name, Guid genreId, bool isAvailable = true)
        => _factory.WithCatalog(db =>
        {
            var movie = new Movie { Name = name, GenreId = genreId, IsAvailable = isAvailable };
            db.Movies.Add(movie);
            db.SaveChanges();
            return movie.Id;
        });

    // Ligne <tr> du tableau des films qui contient ce nom (HTML décodé)
    private static string RowOf(string html, string movieName)
    {
        var rows = Regex.Matches(Http.Decode(html), "<tr>(.*?)</tr>", RegexOptions.Singleline);
        return rows.Select(r => r.Groups[1].Value).Single(r => r.Contains($">{movieName}</a>"));
    }

    // ---------- Genre ----------

    [Fact]
    public async Task Genre_Index_affiche_les_genres_du_seed()
    {
        var html = Http.Decode(await _client.GetStringAsync("/Genre"));
        Assert.Contains("Action", html);
        Assert.Contains("Drame", html);
        Assert.Contains("Science-fiction", html);
    }

    [Fact]
    public async Task Genre_Create_valide_ajoute_et_redirige()
    {
        var response = await Http.PostFormAsync(_client, "/Genre/Create", "/Genre/Create",
            new Dictionary<string, string> { ["Name"] = "Thriller" });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Genre", response.Headers.Location?.OriginalString);
        Assert.Contains("Thriller", await _client.GetStringAsync("/Genre"));
        Assert.True(_factory.WithCatalog(db => db.Genres.Any(g => g.Name == "Thriller")));
    }

    [Fact]
    public async Task Genre_Create_invalide_reaffiche_le_formulaire_avec_erreur()
    {
        var response = await Http.PostFormAsync(_client, "/Genre/Create", "/Genre/Create",
            new Dictionary<string, string> { ["Name"] = "" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("The Name field is required.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Genre_Create_sans_jeton_est_refuse()
    {
        var response = await _client.PostAsync("/Genre/Create",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["Name"] = "Pirate" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(_factory.WithCatalog(db => db.Genres.Any(g => g.Name == "Pirate")));
    }

    // ---------- Movie ----------

    [Fact]
    public async Task Movie_Create_GET_propose_la_liste_des_genres()
    {
        var html = Http.Decode(await _client.GetStringAsync("/Movie/Create"));
        Assert.Contains($"<option value=\"{TestData.Action}\">Action</option>", html);
        Assert.Contains($"<option value=\"{TestData.Drame}\">Drame</option>", html);
        Assert.Contains($"<option value=\"{TestData.ScienceFiction}\">Science-fiction</option>", html);
    }

    [Fact]
    public async Task Movie_Create_valide_ajoute_et_affiche_le_nom_du_genre()
    {
        var response = await Http.PostFormAsync(_client, "/Movie/Create", "/Movie/Create",
            new Dictionary<string, string> { ["Name"] = "Le Parrain", ["GenreId"] = TestData.Drame.ToString() });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Movie", response.Headers.Location?.OriginalString);

        var movie = _factory.WithCatalog(db => db.Movies.Single(m => m.Name == "Le Parrain"));
        Assert.Equal(TestData.Drame, movie.GenreId);
        Assert.True(movie.IsAvailable);

        // Nom du genre dans la liste (et pas son Id)
        var row = RowOf(await _client.GetStringAsync("/Movie?pageSize=100"), "Le Parrain");
        Assert.Contains("<td>Drame</td>", row);
        Assert.DoesNotContain(TestData.Drame.ToString(), row);
    }

    [Fact]
    public async Task Movie_Create_invalide_reaffiche_le_formulaire()
    {
        var response = await Http.PostFormAsync(_client, "/Movie/Create", "/Movie/Create",
            new Dictionary<string, string> { ["Name"] = "", ["GenreId"] = TestData.Action.ToString() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("field-validation-error", html);
        Assert.Contains($"<option selected=\"selected\" value=\"{TestData.Action}\">Action</option>", html);
    }

    [Fact]
    public async Task Movie_Create_sans_jeton_est_refuse()
    {
        var response = await _client.PostAsync("/Movie/Create", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["Name"] = "Pirate", ["GenreId"] = TestData.Action.ToString() }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Movie_Details_lit_le_film_en_base()
    {
        var id = AddMovie("Amélie", TestData.ScienceFiction);
        var html = Http.Decode(await _client.GetStringAsync($"/Movie/Details/{id}"));
        Assert.Contains($"<dd>{id}</dd>", html);
        Assert.Contains("<dd>Amélie</dd>", html);
        Assert.Contains("<dd>Science-fiction</dd>", html);
    }

    [Fact]
    public async Task Movie_Edit_met_a_jour_nom_et_genre_sans_toucher_IsAvailable()
    {
        var id = AddMovie("Titre avant", TestData.Action, isAvailable: false);

        var response = await Http.PostFormAsync(_client, $"/Movie/Edit/{id}", $"/Movie/Edit/{id}",
            new Dictionary<string, string>
            {
                ["Id"] = id.ToString(), ["Name"] = "Titre après", ["GenreId"] = TestData.ScienceFiction.ToString()
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var movie = _factory.WithCatalog(db => db.Movies.AsNoTracking().Single(m => m.Id == id));
        Assert.Equal("Titre après", movie.Name);
        Assert.Equal(TestData.ScienceFiction, movie.GenreId);
        Assert.False(movie.IsAvailable); // pas remis à true (pas de _db.Update(movie))
    }

    [Fact]
    public async Task Movie_Edit_film_inexistant_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/Movie/Edit/9999")).StatusCode);
    }

    [Fact]
    public async Task Movie_Delete_confirmation_puis_suppression()
    {
        var id = AddMovie("A supprimer", TestData.Action);

        var confirm = await _client.GetAsync($"/Movie/Delete/{id}");
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        Assert.Contains("Are you sure you want to delete this?", await confirm.Content.ReadAsStringAsync());

        var response = await Http.PostFormAsync(_client, $"/Movie/Delete/{id}", "/Movie/Delete",
            new Dictionary<string, string> { ["Id"] = id.ToString() });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.False(_factory.WithCatalog(db => db.Movies.Any(m => m.Id == id)));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/Movie/Details/{id}")).StatusCode);
    }
}

// Jeu de données fixe pour vérifier le tri et la pagination.
public class SortPagingAppFactory : TestAppFactory
{
    protected override void Seed(ApplicationDbContext catalog)
    {
        // Depuis le TP3, SeedCatalog ajoute 3 films : on les retire pour garder un jeu de données fixe.
        catalog.Movies.RemoveRange(catalog.Movies);
        catalog.SaveChanges();
        // Genres du seed (genres.json) : Action, Drame, Science-fiction
        catalog.Movies.AddRange(
            new Movie { Name = "Alpha", GenreId = TestData.Drame },
            new Movie { Name = "Bravo", GenreId = TestData.Action },
            new Movie { Name = "Charlie", GenreId = TestData.ScienceFiction },
            new Movie { Name = "Delta", GenreId = TestData.Action },
            new Movie { Name = "Echo", GenreId = TestData.Drame },
            new Movie { Name = "Foxtrot", GenreId = TestData.ScienceFiction },
            new Movie { Name = "Golf", GenreId = TestData.Action });
        catalog.SaveChanges();
    }
}

// TP2-3 : tri dynamique (sortOrder) et pagination (page, pageSize)
public class TP2SortPagingTests : IClassFixture<SortPagingAppFactory>
{
    private readonly HttpClient _client;

    public TP2SortPagingTests(SortPagingAppFactory factory) => _client = factory.CreateClient();

    private async Task<string[]> NamesAsync(string url)
    {
        var html = await _client.GetStringAsync(url);
        return Regex.Matches(html, "href=\"/Movie/Details/\\d+\">([^<]+)</a>")
                    .Select(m => m.Groups[1].Value).ToArray();
    }

    [Fact]
    public async Task Par_defaut_tri_par_nom_et_5_films_par_page()
    {
        Assert.Equal(new[] { "Alpha", "Bravo", "Charlie", "Delta", "Echo" }, await NamesAsync("/Movie"));
        Assert.Equal(new[] { "Foxtrot", "Golf" }, await NamesAsync("/Movie?page=2"));
    }

    [Fact]
    public async Task Tri_par_nom_decroissant()
    {
        Assert.Equal(new[] { "Golf", "Foxtrot", "Echo", "Delta", "Charlie" },
                     await NamesAsync("/Movie?sortOrder=name_desc"));
    }

    [Fact]
    public async Task Tri_par_genre_croissant_et_decroissant()
    {
        // Action < Drame < Science-fiction
        Assert.Equal(new[] { "Bravo", "Delta", "Golf", "Alpha", "Echo", "Charlie", "Foxtrot" },
                     await NamesAsync("/Movie?sortOrder=genre&pageSize=10"));
        Assert.Equal(new[] { "Charlie", "Foxtrot", "Alpha", "Echo", "Bravo", "Delta", "Golf" },
                     await NamesAsync("/Movie?sortOrder=genre_desc&pageSize=10"));
    }

    [Fact]
    public async Task PageSize_et_page()
    {
        Assert.Equal(new[] { "Delta", "Echo", "Foxtrot" }, await NamesAsync("/Movie?page=2&pageSize=3"));
        Assert.Equal(new[] { "Golf" }, await NamesAsync("/Movie?page=3&pageSize=3"));
        // page hors limites : ramenée à la dernière page
        Assert.Equal(new[] { "Golf" }, await NamesAsync("/Movie?page=99&pageSize=3"));
    }

    [Fact]
    public async Task Tri_et_pagination_combines()
    {
        Assert.Equal(new[] { "Bravo", "Alpha" }, await NamesAsync("/Movie?sortOrder=name_desc&page=2"));
    }

    [Fact]
    public async Task Liens_de_tri_et_navigation()
    {
        var page1 = await _client.GetStringAsync("/Movie");
        Assert.Contains("href=\"/Movie?sortOrder=name_desc&amp;pageSize=5\">Nom</a>", page1);
        Assert.Contains("href=\"/Movie?sortOrder=genre&amp;pageSize=5\">Genre</a>", page1);
        Assert.Contains("href=\"/Movie?page=2&amp;pageSize=5\">Suivant", page1);
        Assert.Contains("Page 1 / 2", page1);

        var page2 = await _client.GetStringAsync("/Movie?sortOrder=genre&page=2");
        Assert.Contains("href=\"/Movie?sortOrder=genre&amp;page=1&amp;pageSize=5\">&laquo; Précédent", page2);
        Assert.Contains("href=\"/Movie?sortOrder=genre_desc&amp;pageSize=5\">Genre</a>", page2);
    }
}
