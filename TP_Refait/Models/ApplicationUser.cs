using Microsoft.AspNetCore.Identity;

namespace TP_Refait.Models;

// TP4-II.1.2 : utilisateur Identity enrichi.
public class ApplicationUser : IdentityUser
{
    // Ville saisie à l'inscription (colonne "City" de AspNetUsers)
    public string? City { get; set; }

    // Identifiant du Customer dans RentalDb.db. Référence LOGIQUE seulement, SANS clé étrangère :
    // AspNetUsers est dans IdentityDb.db et Customers dans RentalDb.db. Une contrainte FOREIGN KEY ne
    // peut porter que sur des tables d'une même base (SQLite comme SQL Server), et EF Core ne peut pas
    // modéliser une navigation vers une entité d'un autre DbContext. L'intégrité est donc assurée par
    // le code (IUserCustomerService, TP4-Q8). Nullable : le client peut ne pas encore exister.
    public int? CustomerId { get; set; }
}
