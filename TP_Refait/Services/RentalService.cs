using Microsoft.EntityFrameworkCore;
using TP_Refait.Data;
using TP_Refait.Models;

namespace TP_Refait.Services;

// TP3-4.1 Location : une opération qui modifie DEUX bases (catalogue + location).
// Deux DbContext = deux connexions = deux transactions : l'opération n'est PAS atomique.
// Sécurisation : concurrence optimiste ([ConcurrencyCheck] sur Movie.IsAvailable)
// + compensation (on annule la 1re écriture si la 2e échoue).
public class RentalService
{
    private readonly ApplicationDbContext _catalog;
    private readonly RentalDbContext _rental;

    public RentalService(ApplicationDbContext catalog, RentalDbContext rental)
    {
        _catalog = catalog;
        _rental = rental;
    }

    // Renvoie null si la location a réussi, sinon le message d'erreur à afficher.
    public async Task<string?> RentAsync(int movieId, int customerId)
    {
        // 1. Vérifications : aucune clé étrangère ne relie les deux bases, c'est au code de le faire.
        if (!await _rental.Customers.AnyAsync(c => c.Id == customerId))
            return "Client introuvable.";

        var movie = await _catalog.Movies.FindAsync(movieId);
        if (movie == null) return "Film introuvable.";
        if (!movie.IsAvailable) return "Ce film est déjà loué.";

        // 2. Première écriture (catalogue) : UPDATE ... WHERE Id = @id AND IsAvailable = 1
        movie.IsAvailable = false;
        try
        {
            await _catalog.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return "Ce film vient d'être loué par quelqu'un d'autre.";
        }

        // 3. Deuxième écriture (location)
        try
        {
            _rental.Rentals.Add(new Rental
            {
                MovieId = movieId,
                CustomerId = customerId,
                RentedAt = DateTime.UtcNow
            });
            await _rental.SaveChangesAsync();
            return null;
        }
        catch (Exception)
        {
            // 4. Compensation : la 2e base a échoué, on remet le film disponible dans la 1re.
            movie.IsAvailable = true;
            await _catalog.SaveChangesAsync();
            return "La location a échoué : le film est de nouveau disponible.";
        }
    }
}
