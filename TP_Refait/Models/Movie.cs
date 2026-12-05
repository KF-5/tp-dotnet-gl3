using System.ComponentModel.DataAnnotations;

namespace TP_Refait.Models;

// TP2 : entité Movie. Relation : chaque film appartient à un genre.
public class Movie
{
    public int Id { get; set; }

    // TP3-4.1 : validation, messages d'erreur en français
    [Required(ErrorMessage = "Le nom du film est obligatoire.")]
    [StringLength(100, MinimumLength = 2,
        ErrorMessage = "Le nom du film doit contenir entre 2 et 100 caractères.")]
    public string Name { get; set; } = string.Empty;

    public Guid GenreId { get; set; }     // TP3-3 : Guid, comme Genre.Id
    public Genre? Genre { get; set; }

    // TP2 partie avancée 1 : disponibilité du film (migration AddIsAvailableToMovie)
    // TP3-4.1 Location : jeton de concurrence optimiste. L'UPDATE devient
    // "... WHERE Id = @id AND IsAvailable = 1" : si un autre utilisateur a loué le film entre
    // la lecture et l'écriture, 0 ligne est modifiée -> DbUpdateConcurrencyException.
    [ConcurrencyCheck]
    public bool IsAvailable { get; set; } = true;
}
