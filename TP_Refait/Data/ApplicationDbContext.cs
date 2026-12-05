using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;

namespace TP_Refait.Data;

// TP2-I.3 : contexte du catalogue. DbContextOptions<ApplicationDbContext> (générique) :
// indispensable dès qu'il y a plusieurs contextes dans l'application.
public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options) { }

    public DbSet<Movie> Movies => Set<Movie>();
    public DbSet<Genre> Genres => Set<Genre>();

    // TP2-I.6 : données initiales (migration SeedGenres)
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Genre>().HasData(
            new Genre { Id = 1, Name = "Action" },
            new Genre { Id = 2, Name = "Drame" },
            new Genre { Id = 3, Name = "Comédie" });
    }
}
