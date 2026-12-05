using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;

namespace TP_Refait.Data;

// TP2 partie avancée 1 : deuxième DbContext (location), sur une autre base (DefaultConnection2).
public class RentalDbContext : DbContext
{
    public RentalDbContext(DbContextOptions<RentalDbContext> options) : base(options) { }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Rental> Rentals => Set<Rental>();

    // Schéma "rental" (code de l'énoncé). SQLite ne gère pas les schémas : EF l'ignore (voir docs/TP2.md).
    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.HasDefaultSchema("rental");
}
