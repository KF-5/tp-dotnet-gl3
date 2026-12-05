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
}
