using System.Net;
using System.Text.RegularExpressions;

namespace TP_Refait.Tests;

// Aides HTTP : jeton anti-falsification et envoi de formulaires.
public static class Http
{
    private static readonly Regex TokenRegex =
        new("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"", RegexOptions.Compiled);

    // Récupère le jeton anti-falsification dans le formulaire de la page (le cookie associé
    // est conservé par le client de test).
    public static async Task<string> GetTokenAsync(HttpClient client, string formPageUrl)
    {
        var response = await client.GetAsync(formPageUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        var match = TokenRegex.Match(html);
        Assert.True(match.Success, $"Pas de jeton anti-falsification dans {formPageUrl}");
        return match.Groups[1].Value;
    }

    // GET du formulaire (jeton) puis POST des champs vers postUrl.
    public static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string formPageUrl, string postUrl, IDictionary<string, string> fields)
    {
        var token = await GetTokenAsync(client, formPageUrl);
        var data = new Dictionary<string, string>(fields) { ["__RequestVerificationToken"] = token };
        return await client.PostAsync(postUrl, new FormUrlEncodedContent(data));
    }

    public static string Decode(string html) => WebUtility.HtmlDecode(html);

    // TP4 : mot de passe des comptes clients de test (respecte la politique : 8+, chiffre, majuscule)
    public const string CustomerPassword = "Client2026";

    // TP4-II.1.8 : connexion par la page Identity scaffoldée. Le cookie d'authentification reste dans le client.
    public static async Task LoginAsync(HttpClient client, string email, string password)
    {
        var response = await PostFormAsync(client, "/Identity/Account/Login", "/Identity/Account/Login",
            new Dictionary<string, string>
            {
                ["Input.Email"] = email, ["Input.Password"] = password, ["Input.RememberMe"] = "false"
            });
        Assert.True(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK);
        if (response.StatusCode == HttpStatusCode.OK)   // client qui suit les redirections
            Assert.DoesNotContain("Invalid login attempt", await response.Content.ReadAsStringAsync());
        else
            Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    // TP4-II.1.8 / II.2 : inscription avec ville (connecte aussi l'utilisateur)
    public static async Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string password, string city)
    {
        var response = await PostFormAsync(client, "/Identity/Account/Register", "/Identity/Account/Register",
            new Dictionary<string, string>
            {
                ["Input.Email"] = email, ["Input.City"] = city,
                ["Input.Password"] = password, ["Input.ConfirmPassword"] = password
            });
        Assert.True(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK);
        return response;
    }
}
