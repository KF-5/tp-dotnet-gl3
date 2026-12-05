namespace TP_Refait.Models;

// TP1-Q5 : client (utilisé par MovieCustomerViewModel et CustomerDetails).
// L'énoncé du TP1 ne donne pas la classe : on reprend la forme de Movie (Id, Name).
public class Customer
{
    public int Id { get; set; }
    public string? Name { get; set; }
}
