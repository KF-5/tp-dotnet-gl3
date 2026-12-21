using TP_Refait.Models;
using TP_Refait.Repositories;

namespace TP_Refait.Services;

// TP3-5 : avis des clients dans MongoDB.
// TP4-I.1 : le service ne touche plus IMongoDatabase ; il passe par IReviewRepository (Q3).
public interface IReviewService
{
    Task<List<Review>> GetByMovieAsync(int movieId);
    Task<double?> GetAverageRatingAsync(int movieId);
    Task<string?> AddAsync(int movieId, int rating, string? comment, string? tags, bool spoiler, string? language);
}

public class ReviewService : IReviewService
{
    private readonly IReviewRepository _reviews;

    public ReviewService(IReviewRepository reviews) => _reviews = reviews;

    public Task<List<Review>> GetByMovieAsync(int movieId) => _reviews.GetByMovieAsync(movieId);

    public Task<double?> GetAverageRatingAsync(int movieId) => _reviews.GetAverageRatingAsync(movieId);

    // Règles métier de l'avis (déplacées du contrôleur) : note 1..5, champs optionnels vides = absents
    // du document. Renvoie null si l'avis est enregistré, sinon le message d'erreur.
    public async Task<string?> AddAsync(int movieId, int rating, string? comment, string? tags,
                                        bool spoiler, string? language)
    {
        if (rating < 1 || rating > 5)
            return "La note doit être comprise entre 1 et 5.";

        var tagList = (tags ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        await _reviews.AddAsync(new Review
        {
            MovieId = movieId,
            Rating = rating,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
            Tags = tagList.Count > 0 ? tagList : null,
            Spoiler = spoiler ? true : null,
            Language = string.IsNullOrWhiteSpace(language) ? null : language.Trim()
        });
        return null;
    }
}
