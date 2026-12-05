var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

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


app.Run();
