namespace TP_Refait.Models;

// TP2 : entité Genre. Relation 1-N : un genre contient plusieurs films.
// TP3-3 : Id en Guid (identifiants stables lus depuis Data/Seed/genres.json).
public class Genre
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ICollection<Movie> Movies { get; set; } = new List<Movie>();
}
