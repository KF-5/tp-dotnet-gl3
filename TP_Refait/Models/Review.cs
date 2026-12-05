using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace TP_Refait.Models;

// TP3-5 : avis client, document MongoDB (collection "reviews").
// Structure variable : les champs optionnels vides ne sont PAS écrits dans le document.
[BsonIgnoreExtraElements]
public class Review
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }

    public int MovieId { get; set; }        // référence logique vers le film (base SQL)
    public int Rating { get; set; }         // note de 1 à 5

    [BsonIgnoreIfNull] public string? Comment { get; set; }
    [BsonIgnoreIfNull] public List<string>? Tags { get; set; }
    [BsonIgnoreIfNull] public bool? Spoiler { get; set; }
    [BsonIgnoreIfNull] public string? Language { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
