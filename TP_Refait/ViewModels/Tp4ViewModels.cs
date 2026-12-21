namespace TP_Refait.ViewModels;

// TP4-I.4 / I.5 : objets renvoyés par les services (aucune entité exposée quand ce n'est pas utile)

// Résultat paginé (TP2-3, TP4-I.4 n°4)
public class PagedResult<T>
{
    public List<T> Items { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalItems { get; set; }
    public int TotalPages { get; set; }
}

// TP4-I.5 n°5 : projection sans exposer l'entité Movie
public class MovieListItemVm
{
    public string Name { get; set; } = "";
    public string GenreName { get; set; } = "";
    public bool IsAvailable { get; set; }
}

// TP4-I.5 n°6 : nombre de films par genre
public class GenreCountVm
{
    public Guid GenreId { get; set; }
    public string GenreName { get; set; } = "";
    public int MovieCount { get; set; }
}

// TP4-I.6, I.5 n°9, Q11 : une location avec le titre du film (autre base) et la date
public class RentalHistoryItemVm
{
    public int RentalId { get; set; }
    public int MovieId { get; set; }
    public string MovieName { get; set; } = "";
    public DateTime RentedAt { get; set; }
}

// TP4-I.5 n°10 : films les plus loués
public class MostRentedMovieVm
{
    public int MovieId { get; set; }
    public string MovieName { get; set; } = "";
    public int RentalCount { get; set; }
}

// TP4-II.4 : ligne de la liste des utilisateurs (UserManagement)
public class UserListItemVm
{
    public string Email { get; set; } = "";
    public string? City { get; set; }
    public int? CustomerId { get; set; }
}
