using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;

namespace TP_Refait.Data;

// TP2-I.3 : contexte du catalogue (Movie, Genre). DbContextOptions<ApplicationDbContext> (générique) :
// indispensable dès qu'il y a plusieurs contextes dans l'application.
// TP3-1 : Customer n'a jamais été déclaré ici (il est dans RentalDbContext) : rien à supprimer.
public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options) { }

    public DbSet<Movie> Movies => Set<Movie>();
    public DbSet<Genre> Genres => Set<Genre>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        // TP3-1 (migration CatalogV2) : relation 1-N Genre -> Movies configurée en API Fluent.
        // Par convention, EF mettait Cascade (supprimer un genre supprimait ses films).
        // DeleteBehavior.Restrict : on ne peut pas supprimer un genre qui contient encore des films.
        mb.Entity<Movie>()
            .HasOne(m => m.Genre)
            .WithMany(g => g.Movies)
            .HasForeignKey(m => m.GenreId)
            .OnDelete(DeleteBehavior.Restrict);

        // TP3-3.2 (migration SeedCatalog) : genres lus depuis Data/Seed/genres.json.
        // Remplace le seed du TP2 (Id int 1, 2, 3) : Genre.Id est maintenant un Guid STABLE
        // (jamais Guid.NewGuid() ici : le modèle changerait à chaque exécution).
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Seed", "genres.json");
        var genres = JsonSerializer.Deserialize<List<Genre>>(
                         File.ReadAllText(path),
                         new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                     ?? new List<Genre>();

        mb.Entity<Genre>().HasData(genres);

        var action = Guid.Parse("84ca0bcd-082c-49cb-aa77-ea2f1f5f8285");
        // L'énoncé écrit "var Science-fiction = ..." : un identifiant C# ne peut pas contenir "-".
        var scienceFiction = Guid.Parse("3f2b8c4e-5a1d-4e7b-9c60-1d2e3f4a5b6c");

        // On ne renseigne que la clé étrangère (GenreId), jamais la navigation (Genre).
        mb.Entity<Movie>().HasData(
            new Movie { Id = 1, Name = "Inception", GenreId = scienceFiction, IsAvailable = true },
            new Movie { Id = 2, Name = "Gladiator", GenreId = action, IsAvailable = true },
            new Movie { Id = 3, Name = "Interstellar", GenreId = scienceFiction, IsAvailable = true });
    }
}
