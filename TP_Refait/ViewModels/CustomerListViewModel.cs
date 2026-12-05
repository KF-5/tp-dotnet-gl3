namespace TP_Refait.ViewModels;

// TP3-2 (méthode 2 : Select) : seulement les colonnes utiles à la liste des clients
public class CustomerListViewModel
{
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string MembershipName { get; set; } = "";
    public int DiscountPercent { get; set; }
}
