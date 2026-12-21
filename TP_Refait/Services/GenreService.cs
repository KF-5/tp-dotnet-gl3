using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;
using TP_Refait.Repositories;

namespace TP_Refait.Services;

// TP4-I.1 : GenreController -> IGenreService -> IGenericRepository<Genre> -> ApplicationDbContext
public interface IGenreService
{
    Task<List<Genre>> GetAllAsync();
    Task<Genre?> GetByIdAsync(Guid id);
    Task CreateAsync(Genre genre);
    Task<bool> UpdateAsync(Guid id, string name);
    Task<bool> CanDeleteGenreAsync(Guid genreId);   // TP4-I.5 n°8
    Task<bool> DeleteAsync(Guid id);
}

public class GenreService : IGenreService
{
    private readonly IGenericRepository<Genre> _genres;
    private readonly IGenericRepository<Movie> _movies;
    private readonly ICatalogUnitOfWork _uow;

    public GenreService(IGenericRepository<Genre> genres, IGenericRepository<Movie> movies, ICatalogUnitOfWork uow)
    {
        _genres = genres;
        _movies = movies;
        _uow = uow;
    }

    public Task<List<Genre>> GetAllAsync()
        => _genres.Query().AsNoTracking().OrderBy(g => g.Name).ToListAsync();

    public Task<Genre?> GetByIdAsync(Guid id) => _genres.GetByIdAsync(id);

    public async Task CreateAsync(Genre genre)
    {
        await _genres.AddAsync(genre);
        await _uow.SaveChangesAsync();
    }

    public async Task<bool> UpdateAsync(Guid id, string name)
    {
        var genre = await _genres.GetByIdAsync(id);
        if (genre == null) return false;
        genre.Name = name;
        await _uow.SaveChangesAsync();
        return true;
    }

    // TP4-I.5 n°8 : vrai UNIQUEMENT si le genre existe (Any) et qu'aucun film ne lui appartient (All).
    //   Any -> SELECT EXISTS (SELECT 1 FROM "Genres" WHERE "Id" = @id)
    //   All -> SELECT NOT EXISTS (SELECT 1 FROM "Movies" WHERE "GenreId" = @id)  (All(p) = !Any(!p))
    public async Task<bool> CanDeleteGenreAsync(Guid genreId)
        => await _genres.Query().AnyAsync(g => g.Id == genreId)
           && await _movies.Query().AllAsync(m => m.GenreId != genreId);

    // La relation est en Restrict (TP2) : on vérifie avant, plutôt que de laisser la base lever une erreur.
    public async Task<bool> DeleteAsync(Guid id)
    {
        if (!await CanDeleteGenreAsync(id)) return false;
        var genre = await _genres.GetByIdAsync(id);
        _genres.Remove(genre!);
        await _uow.SaveChangesAsync();
        return true;
    }
}
