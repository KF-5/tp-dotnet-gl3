namespace TP_Refait.Models;

// TP2 partie avancée 1 : location (Id, MovieId, CustomerId, RentedAt), dans RentalDbContext.
// MovieId est une référence LOGIQUE vers un film de l'autre base : pas de clé étrangère possible.
public class Rental
{
    public int Id { get; set; }
    public int MovieId { get; set; }
    public int CustomerId { get; set; }
    public DateTime RentedAt { get; set; }
}
