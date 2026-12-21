using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;

namespace TP_Refait.Data;

// TP4-II.3 : rôles Admin et Customer + compte administrateur, créés au démarrage s'ils sont absents.
//
// Le mot de passe de l'admin n'est JAMAIS dans le code ni dans un appsettings versionné. Il est lu par
// IConfiguration sous la clé "AdminSeed:Password", qui vient :
//   - en Development, des User Secrets (hors du dépôt, %APPDATA%\Microsoft\UserSecrets\<id>\secrets.json) :
//       dotnet user-secrets set "AdminSeed:Password" "<mot de passe>"
//   - ailleurs, d'une variable d'environnement (le "__" remplace le ":") :
//       $env:AdminSeed__Password = "<mot de passe>"
// L'e-mail, lui, n'est pas un secret : "AdminSeed:Email" dans appsettings.json.
public static class IdentitySeeder
{
    public const string AdminRole = "Admin";
    public const string CustomerRole = "Customer";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(IdentitySeeder));

        // Base non migrée (dotnet ef database update pas encore lancé) : on ne seed pas.
        var db = sp.GetRequiredService<AppIdentityDbContext>();
        if ((await db.Database.GetPendingMigrationsAsync()).Any())
        {
            logger.LogWarning("IdentityDb : migrations en attente, seed des rôles et de l'admin ignoré.");
            return;
        }

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { AdminRole, CustomerRole })
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));

        var config = sp.GetRequiredService<IConfiguration>();
        var email = config["AdminSeed:Email"];
        var password = config["AdminSeed:Password"];          // User Secrets ou variable d'environnement
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("AdminSeed:Email ou AdminSeed:Password absent : compte admin non créé.");
            return;
        }

        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await users.FindByEmailAsync(email);
        if (admin == null)
        {
            admin = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
            var result = await users.CreateAsync(admin, password);
            if (!result.Succeeded)
            {
                logger.LogError("Création de l'admin impossible : {Errors}",
                    string.Join(" ", result.Errors.Select(e => e.Description)));
                return;
            }
        }
        if (!await users.IsInRoleAsync(admin, AdminRole))
            await users.AddToRoleAsync(admin, AdminRole);
    }
}
