using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;

namespace TP_Refait.Repositories;

// TP4-I.3 : repository spécifique (le générique ne connaît pas les navigations ni IsAvailable)
public interface IMovieRepository : IGenericRepository<Movie>
{
    Task<List<Movie>> GetByGenreAsync(Guid genreId);
    Task<List<Movie>> GetAvailableAsync();
}

public class MovieRepository(IEnumerable<DbContext> contexts)
    : GenericRepository<Movie>(contexts), IMovieRepository
{
    public Task<List<Movie>> GetByGenreAsync(Guid genreId)
        => Set.AsNoTracking()
              .Include(m => m.Genre)
              .Where(m => m.GenreId == genreId)
              .ToListAsync();

    // Eager loading du Genre (Include -> JOIN)
    public Task<List<Movie>> GetAvailableAsync()
        => Set.AsNoTracking()
              .Include(m => m.Genre)
              .Where(m => m.IsAvailable)
              .ToListAsync();
}
