namespace TP_Refait.Models;

// TP2 : entité Genre. Relation 1-N (TP2 C'est à vous 1) : un genre contient plusieurs films.
public class Genre
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ICollection<Movie> Movies { get; set; } = new List<Movie>();
}
