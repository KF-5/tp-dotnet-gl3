using System.ComponentModel.DataAnnotations;

namespace TP_Refait.Models;

// TP3-1 : Customer appartient au contexte de location (RentalDbContext).
// (Aussi utilisé par la liste statique du TP1, Q5 et Q6.)
public class Customer
{
    public int Id { get; set; }
    [Required, StringLength(100)]
    public string Name { get; set; } = "";
    [EmailAddress]
    public string? Email { get; set; }
    public int MembershipTypeId { get; set; }
    public MembershipType? MembershipType { get; set; }
    public ICollection<Rental> Rentals { get; set; } = new List<Rental>();
}
