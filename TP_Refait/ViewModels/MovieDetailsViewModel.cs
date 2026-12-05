using TP_Refait.Models;

namespace TP_Refait.ViewModels;

// TP3-5 : film (SQL) + avis et note moyenne (MongoDB) pour la vue Details
public class MovieDetailsViewModel
{
    public Movie Movie { get; set; } = new();
    public List<Review> Reviews { get; set; } = new();
    public double? AverageRating { get; set; }
}
