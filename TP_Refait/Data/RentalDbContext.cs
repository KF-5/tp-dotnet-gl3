using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;

namespace TP_Refait.Data;

// TP2 partie avancée 1 : deuxième DbContext (location), sur une autre base (DefaultConnection2).
public class RentalDbContext : DbContext
{
    public RentalDbContext(DbContextOptions<RentalDbContext> options) : base(options) { }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Rental> Rentals => Set<Rental>();
    public DbSet<MembershipType> MembershipTypes => Set<MembershipType>();   // TP3-1

    protected override void OnModelCreating(ModelBuilder mb)
    {
        // Schéma "rental" (code de l'énoncé). SQLite ne gère pas les schémas : EF l'ignore (voir docs/TP2.md).
        mb.HasDefaultSchema("rental");

        // TP3-1 : relations 1-N en API Fluent et choix du DeleteBehavior.
        // Restrict : on ne supprime pas un type d'abonnement encore utilisé par des clients...
        mb.Entity<Customer>()
            .HasOne(c => c.MembershipType)
            .WithMany()
            .HasForeignKey(c => c.MembershipTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        // ... ni un client qui a des locations (on garde l'historique des locations).
        mb.Entity<Rental>()
            .HasOne(r => r.Customer)
            .WithMany(c => c.Rentals)
            .HasForeignKey(r => r.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        // TP3-3.3 (migration SeedRental) : chaque contexte seed ses propres tables
        // (le catalogue ne peut pas semer des clients). Clés primaires explicites.
        mb.Entity<MembershipType>().HasData(
            new MembershipType { Id = 1, Name = "Standard", DiscountPercent = 0 },
            new MembershipType { Id = 2, Name = "Premium", DiscountPercent = 10 },
            new MembershipType { Id = 3, Name = "Gold", DiscountPercent = 20 });

        mb.Entity<Customer>().HasData(
            new Customer { Id = 1, Name = "Amal Ben Salah", Email = "amal@example.com", MembershipTypeId = 2 },
            new Customer { Id = 2, Name = "Youssef Trabelsi", Email = "youssef@example.com", MembershipTypeId = 1 });
    }
}
