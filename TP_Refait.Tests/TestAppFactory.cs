using Microsoft.AspNetCore.Mvc.Testing;

namespace TP_Refait.Tests;

// Fabrique de l'application pour les tests d'intégration HTTP.
public class TestAppFactory : WebApplicationFactory<Program>
{
    // Client qui ne suit pas les redirections (pour vérifier les 302).
    public HttpClient CreateNoRedirectClient()
        => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
}
