using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MongoDB.Driver;
using TP_Refait.Data;
using TP_Refait.Models;
using TP_Refait.Repositories;
using TP_Refait.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

// TP2-I.4 : enregistrement du DbContext du catalogue (SQLite au lieu de SQL Server, voir docs/TP2.md)
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// TP2 partie avancée 1 : deuxième DbContext (location), sur une autre base
builder.Services.AddDbContext<RentalDbContext>(options =>
    options.UseSqlite(
        builder.Configuration.GetConnectionString("DefaultConnection2")));

// TP2 partie avancée 2 : connexion MongoDB (avis clients).
// Pas de DbContext ni de migration : un client (thread-safe, Singleton) et une base.
// La chaîne est lue à la résolution du service (la base est créée au premier écrit).
builder.Services.AddSingleton<IMongoClient>(sp =>
    new MongoClient(sp.GetRequiredService<IConfiguration>().GetConnectionString("MongoDb")));
builder.Services.AddSingleton(sp =>
{
    var url = new MongoUrl(sp.GetRequiredService<IConfiguration>().GetConnectionString("MongoDb"));
    return sp.GetRequiredService<IMongoClient>().GetDatabase(url.DatabaseName);
});

// TP4-Q1 : chaque contexte est AUSSI exposé sous la classe de base DbContext (même instance scoped).
// GenericRepository<T> reçoit IEnumerable<DbContext> et garde celui dont le modèle contient T.
builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<RentalDbContext>());

// TP4-I.2 : repository générique (enregistrement de l'énoncé)
builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));

// TP4-Q2 : une unité de travail par base (SaveChangesAsync appelé par les services, jamais par les repositories)
builder.Services.AddScoped<ICatalogUnitOfWork, CatalogUnitOfWork>();
builder.Services.AddScoped<IRentalUnitOfWork, RentalUnitOfWork>();

// TP4-I.3 : repositories spécifiques
builder.Services.AddScoped<IMovieRepository, MovieRepository>();
builder.Services.AddSingleton<IReviewRepository, ReviewRepository>(); // Singleton : IMongoDatabase est thread-safe

// TP4-I.4 à I.7 : services (Scoped : ils dépendent de repositories Scoped, voir Q5)
builder.Services.AddScoped<IMovieService, MovieService>();
builder.Services.AddScoped<IGenreService, GenreService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IRentalService, RentalService>();
builder.Services.AddScoped<IReviewService, ReviewService>();

// TP4-II.1 / Q6 : Identity dans un TROISIÈME contexte, sur sa propre base (IdentityDb.db)
builder.Services.AddDbContext<AppIdentityDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("IdentityConnection")));

// TP4-II.1.4 : enregistrement de l'énoncé
builder.Services.AddDefaultIdentity<ApplicationUser>(o => o.SignIn.RequireConfirmedAccount = false)
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppIdentityDbContext>();
builder.Services.AddRazorPages();

// TP4-II.1.6 : politique de mot de passe
builder.Services.Configure<IdentityOptions>(o =>
{
    o.Password.RequiredLength = 8;
    o.Password.RequireDigit = true;
    o.Password.RequireUppercase = true;
    o.Password.RequireLowercase = true;
    o.Password.RequireNonAlphanumeric = false;
});

// TP4-II.2 / Q8 : lien utilisateur -> Customer (création idempotente et paresseuse)
builder.Services.AddScoped<IUserCustomerService, UserCustomerService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

// TP4-II.1.5 : UseAuthentication AVANT UseAuthorization (Q7 : voir docs/TP4.md pour l'inversion).
// UseAuthentication lit le cookie et remplit HttpContext.User ; UseAuthorization décide ensuite,
// d'après ce User, si l'endpoint ([Authorize], [AllowAnonymous]) est accessible.
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

// TP1-Q1 à Q3 : ByRelease en routage CONVENTIONNEL (route placée AVANT "default").
//   Q1 : pattern "Movie/released/{year}/{month}"
//   Q2 : "{month?}" rend le mois optionnel (avec int? month dans l'action)
//   Q3 : contraintes {year:int:length(4)} et {month:int:range(1,12)}
// Mis en commentaire à la Q4 : ByRelease porte maintenant un attribut [Route],
// et une action routée par attribut n'est plus atteignable par une route conventionnelle.
// app.MapControllerRoute(
//     name: "movieByRelease",
//     pattern: "Movie/released/{year:int:length(4)}/{month:int:range(1,12)?}",
//     defaults: new { controller = "Movie", action = "ByRelease" });

// TP1-Q4 : MapControllers() enregistre les routes définies par attributs ([Route], [HttpGet]...).
// Voir docs/TP1.md : avec MapControllerRoute() présent, les routes par attributs marchent aussi
// sans cette ligne (même source d'endpoints) ; on la garde pour rendre l'intention explicite.
app.MapControllers();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.MapRazorPages();   // TP4-II.1.5 : pages Identity (/Identity/Account/Login, Register, Logout...)

// TP4-II.3 : rôles Admin/Customer et compte admin, si absents
await IdentitySeeder.SeedAsync(app.Services);

app.Run();
