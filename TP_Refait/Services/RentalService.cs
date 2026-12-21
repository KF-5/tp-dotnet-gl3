using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;
using TP_Refait.Repositories;
using TP_Refait.ViewModels;

namespace TP_Refait.Services;

// TP3-4.1 / TP4-I.6 : service qui traverse DEUX contextes (catalogue : Movie ; location : Rental, Customer).
public interface IRentalService
{
    Task<string?> RentAsync(int movieId, int customerId);                         // TP3-4.1, TP4-II.5, Q10
    Task<List<RentalHistoryItemVm>> GetRentalHistoryAsync(int customerId);        // TP4-I.6, Q4
    Task<List<RentalHistoryItemVm>> GetLastRentalsAsync(int customerId, int n);   // TP4-I.5 n°9
    Task<List<MostRentedMovieVm>> GetMostRentedMoviesAsync(int top);              // TP4-I.5 n°10
    Task<List<Movie>> GetNeverRentedMoviesAsync();                                // TP4-I.5 n°11
    Task<double> GetAverageRentalsPerCustomerAsync();                             // TP4-I.5 n°12
    Task<RentalHistoryItemVm?> GetRentalDetailsAsync(int rentalId, int customerId); // TP4-Q11
}

public class RentalService : IRentalService
{
    private readonly IMovieRepository _movies;                 // CinemaDb (ApplicationDbContext)
    private readonly ICatalogUnitOfWork _catalogUow;
    private readonly IGenericRepository<Rental> _rentals;      // RentalDb (RentalDbContext)
    private readonly IGenericRepository<Customer> _customers;
    private readonly IRentalUnitOfWork _rentalUow;

    public RentalService(IMovieRepository movies, ICatalogUnitOfWork catalogUow,
                         IGenericRepository<Rental> rentals, IGenericRepository<Customer> customers,
                         IRentalUnitOfWork rentalUow)
    {
        _movies = movies;
        _catalogUow = catalogUow;
        _rentals = rentals;
        _customers = customers;
        _rentalUow = rentalUow;
    }

    // Deux DbContext = deux connexions = deux transactions : l'opération n'est PAS atomique.
    // Sécurisation : concurrence optimiste ([ConcurrencyCheck] sur Movie.IsAvailable, TP4-Q10)
    // + compensation (on annule la 1re écriture si la 2e échoue).
    // Renvoie null si la location a réussi, sinon le message métier à afficher.
    public async Task<string?> RentAsync(int movieId, int customerId)
    {
        // 1. Vérifications : aucune clé étrangère ne relie les deux bases, c'est au code de le faire.
        if (!await _customers.Query().AnyAsync(c => c.Id == customerId))
            return "Client introuvable.";

        var movie = await _movies.GetByIdAsync(movieId);
        if (movie == null) return "Film introuvable.";
        if (!movie.IsAvailable) return "Ce film est déjà loué.";

        // 2. Première écriture (catalogue) : UPDATE "Movies" SET "IsAvailable" = 0
        //    WHERE "Id" = @id AND "IsAvailable" = 1   <- condition ajoutée par [ConcurrencyCheck]
        movie.IsAvailable = false;
        try
        {
            await _catalogUow.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // TP4-Q10 : 0 ligne modifiée -> un autre client a loué le film entre notre lecture et notre
            // écriture. On ne crée PAS de Rental et on affiche un message métier.
            return "Ce film vient d'être loué par quelqu'un d'autre.";
        }

        // 3. Deuxième écriture (location)
        try
        {
            await _rentals.AddAsync(new Rental
            {
                MovieId = movieId,
                CustomerId = customerId,
                RentedAt = DateTime.UtcNow
            });
            await _rentalUow.SaveChangesAsync();
            return null;
        }
        catch (Exception)
        {
            // 4. Compensation : la 2e base a échoué, on remet le film disponible dans la 1re.
            movie.IsAvailable = true;
            await _catalogUow.SaveChangesAsync();
            return "La location a échoué : le film est de nouveau disponible.";
        }
    }

    // TP4-I.6 / Q4 : historique = 2 requêtes, quel que soit le nombre de locations (pas de N+1).
    //   requête 1 (RentalDb) : les locations du client ;
    //   requête 2 (CinemaDb) : les titres de TOUS les films concernés en une fois (WHERE "Id" IN (...)) ;
    //   puis jointure EN MÉMOIRE via un dictionnaire Id -> titre.
    public Task<List<RentalHistoryItemVm>> GetRentalHistoryAsync(int customerId)
        => ToHistoryAsync(_rentals.Query()
            .AsNoTracking()
            .Where(r => r.CustomerId == customerId)
            .OrderByDescending(r => r.RentedAt)
            .ThenByDescending(r => r.Id));

    // TP4-I.5 n°9 : les n dernières locations d'un client (OrderByDescending + Take -> ORDER BY ... LIMIT)
    public Task<List<RentalHistoryItemVm>> GetLastRentalsAsync(int customerId, int n)
        => ToHistoryAsync(_rentals.Query()
            .AsNoTracking()
            .Where(r => r.CustomerId == customerId)
            .OrderByDescending(r => r.RentedAt)
            .ThenByDescending(r => r.Id)
            .Take(n));

    private async Task<List<RentalHistoryItemVm>> ToHistoryAsync(IQueryable<Rental> rentalsQuery)
    {
        var rentals = await rentalsQuery.ToListAsync();                                    // requête 1

        var movieIds = rentals.Select(r => r.MovieId).Distinct().ToList();
        var titles = await _movies.Query()                                                 // requête 2
            .Where(m => movieIds.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => m.Name);

        return rentals
            .Select(r => new RentalHistoryItemVm
            {
                RentalId = r.Id,
                MovieId = r.MovieId,
                MovieName = titles.GetValueOrDefault(r.MovieId, "(film supprimé)"),
                RentedAt = r.RentedAt
            })
            .ToList();
    }

    // TP4-I.5 n°10 : regroupement et comptage en SQL (GROUP BY "MovieId" ... ORDER BY COUNT(*) DESC LIMIT @top)
    // dans la base de location, puis titres lus en UNE requête dans le catalogue.
    public async Task<List<MostRentedMovieVm>> GetMostRentedMoviesAsync(int top)
    {
        var counts = await _rentals.Query()
            .GroupBy(r => r.MovieId)
            .Select(g => new { MovieId = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.MovieId)
            .Take(top)
            .ToListAsync();

        var ids = counts.Select(c => c.MovieId).ToList();
        var titles = await _movies.Query()
            .Where(m => ids.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => m.Name);

        return counts
            .Select(c => new MostRentedMovieVm
            {
                MovieId = c.MovieId,
                MovieName = titles.GetValueOrDefault(c.MovieId, "(film supprimé)"),
                RentalCount = c.Count
            })
            .ToList();
    }

    // TP4-I.5 n°11 : deux contextes -> pas de sous-requête SQL possible entre les bases.
    //   1) Ids des films déjà loués (RentalDb, SELECT DISTINCT) ;
    //   2) Except : ids du catalogue moins ids loués (en mémoire, sur des entiers seulement) ;
    //   3) Contains : chargement des films restants (CinemaDb, WHERE "Id" IN (...)).
    public async Task<List<Movie>> GetNeverRentedMoviesAsync()
    {
        var rentedIds = await _rentals.Query().Select(r => r.MovieId).Distinct().ToListAsync();
        var catalogIds = await _movies.Query().Select(m => m.Id).ToListAsync();

        var neverRentedIds = catalogIds.Except(rentedIds).ToList();

        return await _movies.Query()
            .AsNoTracking()
            .Include(m => m.Genre)
            .Where(m => neverRentedIds.Contains(m.Id))
            .OrderBy(m => m.Name)
            .ToListAsync();
    }

    // TP4-I.5 n°12 : moyenne du nombre de locations PAR CLIENT, clients sans location compris (0).
    //   SELECT AVG(CAST((SELECT COUNT(*) FROM rental.Rentals r WHERE c.Id = r.CustomerId) AS REAL)) FROM rental.Customers c
    // AverageAsync lève une exception sur une séquence vide : 0 s'il n'y a aucun client.
    public async Task<double> GetAverageRentalsPerCustomerAsync()
    {
        if (!await _customers.Query().AnyAsync()) return 0;
        return await _customers.Query().AverageAsync(c => (double)c.Rentals.Count());
    }

    // TP4-Q11 : contrôle de propriété DANS LA REQUÊTE (Id ET CustomerId). Une location d'un autre client
    // donne null -> 404 : on ne révèle même pas qu'elle existe.
    // Version vulnérable (IDOR), gardée pour le compte rendu :
    //     .Where(r => r.Id == rentalId)          // n'importe quel client lit n'importe quelle location
    public async Task<RentalHistoryItemVm?> GetRentalDetailsAsync(int rentalId, int customerId)
    {
        var rental = await _rentals.Query()
            .AsNoTracking()
            .Where(r => r.Id == rentalId && r.CustomerId == customerId)
            .FirstOrDefaultAsync();
        if (rental == null) return null;

        var movie = await _movies.GetByIdAsync(rental.MovieId);
        return new RentalHistoryItemVm
        {
            RentalId = rental.Id,
            MovieId = rental.MovieId,
            MovieName = movie?.Name ?? "(film supprimé)",
            RentedAt = rental.RentedAt
        };
    }
}
