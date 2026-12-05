namespace TP_Refait.Models;

// TP2 : entité Movie. Relation (TP2 C'est à vous 1) : chaque film appartient à un genre.
public class Movie
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int GenreId { get; set; }
    public Genre? Genre { get; set; }

    // TP2 partie avancée 1 : disponibilité du film (migration AddIsAvailableToMovie)
    public bool IsAvailable { get; set; } = true;
}
