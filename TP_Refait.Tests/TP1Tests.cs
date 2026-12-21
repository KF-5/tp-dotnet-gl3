using System.Net;
using TP_Refait.Data;
using TP_Refait.Models;

namespace TP_Refait.Tests;

// Depuis le TP2, les films viennent de la base : on y met les films de la maquette du TP1-Q7.
// Depuis le TP3, la migration SeedCatalog fournit déjà Inception (Id 1), Gladiator et Interstellar ;
// on ajoute les deux films manquants de la maquette.
public class TP1AppFactory : TestAppFactory
{
    protected override void Seed(ApplicationDbContext catalog)
    {
        catalog.Movies.AddRange(
            new Movie { Name = "The Matrix", GenreId = TestData.ScienceFiction },
            new Movie { Name = "Blade Runner 2049", GenreId = TestData.ScienceFiction });
        catalog.SaveChanges();
    }
}

// TP1 : routage (conventionnel + attributs), ViewModel, vues
public class TP1Tests : IClassFixture<TP1AppFactory>
{
    private readonly HttpClient _client;

    // TP4 : /Movie/Edit est réservé au rôle Admin -> client connecté en admin
    public TP1Tests(TP1AppFactory factory) => _client = factory.CreateAdminClient(followRedirects: true);

    [Theory]
    [InlineData("/Movie")]
    [InlineData("/Movie/Index")]
    public async Task Index_repond_sur_les_deux_routes(string url)
    {
        var response = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Liste des Films", html);
    }

    [Fact]
    public async Task Index_affiche_le_tableau_de_la_maquette()
    {
        var html = await _client.GetStringAsync("/Movie");
        Assert.Contains("<th>ID</th>", html);
        Assert.Contains(">Nom</a></th>", html); // depuis le TP2-3 : en-tête = lien de tri
        Assert.Contains("<th>Image</th>", html);
        foreach (var name in new[] { "Inception", "The Matrix", "Interstellar", "Blade Runner 2049" })
            Assert.Contains(name, html);
        Assert.Contains("href=\"/Movie/Details/1\"", html);
    }

    // Au TP1, Edit retournait Content("Test Id" + id). Le TP2 le remplace par un vrai formulaire
    // d'édition ; la route par attribut /Movie/Edit/{id:int} (TP1-Q4) est conservée.
    [Fact]
    public async Task Edit_route_par_attribut_avec_id()
    {
        var response = await _client.GetAsync("/Movie/Edit/1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("value=\"Inception\"", html);
        Assert.Contains("action=\"/Movie/Edit/1\"", html);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/Movie/Edit/abc")).StatusCode);
    }

    [Fact]
    public async Task ByRelease_annee_et_mois()
    {
        var response = await _client.GetAsync("/Movie/released/2020/03");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ByRelease : year=2020, month=3", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ByRelease_mois_optionnel()
    {
        var response = await _client.GetAsync("/Movie/released/2020");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ByRelease : year=2020", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/Movie/released/20/03")]   // year : pas 4 chiffres
    [InlineData("/Movie/released/2020/13")] // month : hors de 1..12
    [InlineData("/Movie/released/2020/00")]
    [InlineData("/Movie/released/abcd")]
    public async Task ByRelease_contraintes_donnent_404(string url)
    {
        var response = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CustomerDetails_client_existant()
    {
        var text = await _client.GetStringAsync("/Movie/CustomerDetails/2");
        Assert.Equal("Sarra", text);
    }

    [Fact]
    public async Task CustomerDetails_client_introuvable()
    {
        var text = await _client.GetStringAsync("/Movie/CustomerDetails/99");
        Assert.Equal("Client introuvable", text);
    }

    [Fact]
    public async Task Details_affiche_id_et_nom()
    {
        var response = await _client.GetAsync("/Movie/Details/1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Détails du Film", html);
        Assert.Contains("<dd>1</dd>", html);
        Assert.Contains("<dd>Inception</dd>", html);
    }

    [Fact]
    public async Task Details_film_inexistant_404()
    {
        var response = await _client.GetAsync("/Movie/Details/999");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task MovieCustomers_affiche_le_film_puis_les_clients()
    {
        var html = await _client.GetStringAsync("/Movie/MovieCustomers/1");
        var iMovie = html.IndexOf("<h2>Inception</h2>", StringComparison.Ordinal);
        Assert.True(iMovie >= 0);
        foreach (var name in new[] { "Ali", "Sarra", "Mehdi" })
            Assert.True(html.IndexOf($"<li>{name}</li>", StringComparison.Ordinal) > iMovie);
    }
}
