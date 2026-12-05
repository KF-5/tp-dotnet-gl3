using MongoDB.Driver;
using TP_Refait.Models;

namespace TP_Refait.Services;

// TP3-5 : avis des clients dans MongoDB (pas de DbContext, pas de migration).
public class ReviewService
{
    private readonly IMongoCollection<Review> _reviews;

    public ReviewService(IMongoDatabase database)
        => _reviews = database.GetCollection<Review>("reviews");

    // Récupérer tous les avis d'un film (les plus récents d'abord)
    public Task<List<Review>> GetByMovieAsync(int movieId)
        => _reviews.Find(r => r.MovieId == movieId)
                   .SortByDescending(r => r.CreatedAt)
                   .ToListAsync();

    // Insérer un avis
    public Task AddAsync(Review review)
        => _reviews.InsertOneAsync(review);

    // Moyenne des notes, calculée par MongoDB ($match + $group / $avg). null s'il n'y a aucun avis.
    public async Task<double?> GetAverageRatingAsync(int movieId)
    {
        var result = await _reviews.Aggregate()
            .Match(r => r.MovieId == movieId)
            .Group(r => r.MovieId, g => new { Average = g.Average(r => r.Rating) })
            .FirstOrDefaultAsync();
        return result?.Average;
    }
}
