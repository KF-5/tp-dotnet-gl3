using System.ComponentModel.DataAnnotations;

namespace TP_Refait.Models;

// TP3-1 : type d'abonnement (contexte de location)
public class MembershipType
{
    public int Id { get; set; }
    [Required, StringLength(50)]
    public string Name { get; set; } = "";
    public int DiscountPercent { get; set; }
}
