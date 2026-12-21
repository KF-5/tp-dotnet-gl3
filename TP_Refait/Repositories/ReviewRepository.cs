using MongoDB.Driver;
using TP_Refait.Models;

namespace TP_Refait.Repositories;

// TP4-I.3 / Q3 : repository des avis MongoDB. Il n'hérite PAS de IGenericRepository<T> :
//  - IGenericRepository<T> est un contrat EF Core (IQueryable traduit en SQL, Update/Remove sur un
//    change tracker, enregistrement différé jusqu'à SaveChanges / unité de travail) ;
//  - MongoDB n'a ni DbContext, ni suivi des modifications, ni unité de travail : InsertOne écrit
//    immédiatement, l'Id est une chaîne ObjectId, et la moyenne se calcule avec un pipeline $group.
// Hériter forcerait à implémenter des méthodes sans sens (Update sans suivi, Remove sans SaveChanges)
// ou à lever NotImplementedException (violation du principe de substitution de Liskov).
public interface IReviewRepository
{
    Task<List<Review>> GetByMovieAsync(int movieId);
    Task AddAsync(Review review);
    Task<double?> GetAverageRatingAsync(int movieId);
}

public class ReviewRepository : IReviewRepository
{
    private readonly IMongoCollection<Review> _reviews;

    public ReviewRepository(IMongoDatabase database)
        => _reviews = database.GetCollection<Review>("reviews");

    // Tous les avis d'un film (les plus récents d'abord)
    public Task<List<Review>> GetByMovieAsync(int movieId)
        => _reviews.Find(r => r.MovieId == movieId)
                   .SortByDescending(r => r.CreatedAt)
                   .ToListAsync();

    public Task AddAsync(Review review) => _reviews.InsertOneAsync(review);

    // Moyenne calculée par MongoDB ($match + $group / $avg) ; null s'il n'y a aucun avis
    public async Task<double?> GetAverageRatingAsync(int movieId)
    {
        var result = await _reviews.Aggregate()
            .Match(r => r.MovieId == movieId)
            .Group(r => r.MovieId, g => new { Average = g.Average(r => r.Rating) })
            .FirstOrDefaultAsync();
        return result?.Average;
    }
}
