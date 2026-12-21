using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;
using TP_Refait.Repositories;
using TP_Refait.ViewModels;

namespace TP_Refait.Services;

// TP4-I.4 / I.5 : service du catalogue. Toutes les requêtes LINQ porteuses d'une règle métier
// (filtre composé, tri, projection, regroupement) sont ici, en syntaxe méthode (dot notation).
public interface IMovieService
{
    // I.4
    Task<List<Movie>> GetByGenreNameAsync(string genreName);                           // 1
    Task<List<Movie>> GetAllOrderedByNameThenGenreAsync();                             // 2
    Task<List<Movie>> GetByGenreIdAsync(Guid genreId);                                 // 3
    Task<PagedResult<Movie>> GetAvailableByGenreAsync(Guid genreId, string? sortOrder, int page, int pageSize); // 4
    string GetAvailableByGenreSql(Guid genreId, string? sortOrder, int page, int pageSize);                  // 4 (SQL)
    Task<PagedResult<Movie>> GetAvailableByGenreTooEarlyAsync(Guid genreId, string? sortOrder, int page, int pageSize); // 4 bis
    string GetAvailableByGenreTooEarlySql(Guid genreId);                                                     // 4 bis (SQL)

    // I.5
    Task<List<MovieListItemVm>> GetMovieListAsync();                                   // 5
    Task<List<GenreCountVm>> GetMovieCountByGenreAsync();                              // 6
    Task<List<Movie>> SearchAsync(string? keyword, Guid? genreId, bool onlyAvailable); // 7

    // Pages du catalogue (TP2/TP3, déplacées du contrôleur vers le service)
    Task<PagedResult<Movie>> GetPagedAsync(string? sortOrder, int page, int pageSize);
    Task<Movie?> GetDetailsAsync(int id);
    Task<Movie?> GetByIdAsync(int id);
    Task<bool> ExistsAsync(int id);
    Task CreateAsync(Movie movie);
    Task<bool> UpdateAsync(int id, string name, Guid genreId);
    Task DeleteAsync(int id);
    Task<List<Genre>> GetGenresAsync();
}

public class MovieService : IMovieService
{
    private readonly IMovieRepository _movies;
    private readonly IGenericRepository<Genre> _genres;
    private readonly ICatalogUnitOfWork _uow;

    public MovieService(IMovieRepository movies, IGenericRepository<Genre> genres, ICatalogUnitOfWork uow)
    {
        _movies = movies;
        _genres = genres;
        _uow = uow;
    }

    // ---------------- I.4 ----------------

    // 1. Films d'un genre choisi par l'utilisateur (par son nom, insensible à la casse)
    public Task<List<Movie>> GetByGenreNameAsync(string genreName)
    {
        var name = genreName.Trim().ToLower();
        return _movies.Query()
            .AsNoTracking()
            .Include(m => m.Genre)
            .Where(m => m.Genre!.Name.ToLower() == name)
            .OrderBy(m => m.Name)
            .ToListAsync();
    }

    // 2. Tous les films par nom croissant, puis par genre (ThenBy)
    public Task<List<Movie>> GetAllOrderedByNameThenGenreAsync()
        => _movies.Query()
            .AsNoTracking()
            .Include(m => m.Genre)
            .OrderBy(m => m.Name)
            .ThenBy(m => m.Genre!.Name)
            .ToListAsync();

    // 3. Films par GenreId (méthode du repository spécifique)
    public async Task<List<Movie>> GetByGenreIdAsync(Guid genreId)
        => (await _movies.GetByGenreAsync(genreId)).OrderBy(m => m.Name).ToList();

    // 4. Films DISPONIBLES d'un genre, avec tri et pagination : tout est composé sur IQueryable,
    //    la requête part en base une seule fois (exécution différée) avec ORDER BY ... LIMIT ... OFFSET.
    private IQueryable<Movie> AvailableByGenreBaseQuery(Guid genreId)
        => _movies.Query()
            .AsNoTracking()
            .Include(m => m.Genre)
            .Where(m => m.GenreId == genreId && m.IsAvailable);

    private IQueryable<Movie> AvailableByGenreQuery(Guid genreId, string? sortOrder)
    {
        var query = AvailableByGenreBaseQuery(genreId);

        return sortOrder == "name_desc"
            ? query.OrderByDescending(m => m.Name).ThenBy(m => m.Id)
            : query.OrderBy(m => m.Name).ThenBy(m => m.Id);
    }

    private static (int page, int pageSize) Normalize(int page, int pageSize)
        => (Math.Max(1, page), pageSize < 1 ? 5 : pageSize);

    public async Task<PagedResult<Movie>> GetAvailableByGenreAsync(Guid genreId, string? sortOrder, int page, int pageSize)
    {
        (page, pageSize) = Normalize(page, pageSize);
        var query = AvailableByGenreQuery(genreId, sortOrder);
        var total = await query.CountAsync();
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new PagedResult<Movie>
        {
            Items = items, Page = page, PageSize = pageSize, TotalItems = total,
            TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize))
        };
    }

    // SQL réellement envoyé pour la page demandée (ToQueryString)
    public string GetAvailableByGenreSql(Guid genreId, string? sortOrder, int page, int pageSize)
    {
        (page, pageSize) = Normalize(page, pageSize);
        return AvailableByGenreQuery(genreId, sortOrder)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToQueryString();
    }

    // 4 bis. Version VOLONTAIREMENT MAUVAISE : ToList() trop tôt. Le SQL ne contient plus ni le tri ni
    // LIMIT/OFFSET : TOUS les films disponibles du genre sont chargés, puis triés et paginés en mémoire.
    public async Task<PagedResult<Movie>> GetAvailableByGenreTooEarlyAsync(Guid genreId, string? sortOrder, int page, int pageSize)
    {
        (page, pageSize) = Normalize(page, pageSize);
        List<Movie> all = await AvailableByGenreBaseQuery(genreId)
            .ToListAsync();                         // <- exécution immédiate ici

        IEnumerable<Movie> sorted = sortOrder == "name_desc"   // LINQ to Objects à partir d'ici
            ? all.OrderByDescending(m => m.Name).ThenBy(m => m.Id)
            : all.OrderBy(m => m.Name).ThenBy(m => m.Id);

        return new PagedResult<Movie>
        {
            Items = sorted.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            Page = page, PageSize = pageSize, TotalItems = all.Count,
            TotalPages = Math.Max(1, (int)Math.Ceiling(all.Count / (double)pageSize))
        };
    }

    // Seule la partie AVANT ToList() est traduite en SQL : ni ORDER BY, ni LIMIT/OFFSET.
    public string GetAvailableByGenreTooEarlySql(Guid genreId)
        => AvailableByGenreBaseQuery(genreId).ToQueryString();

    // ---------------- I.5 ----------------

    // 5. Projection (Select) : l'entité Movie n'est jamais exposée
    public Task<List<MovieListItemVm>> GetMovieListAsync()
        => _movies.Query()
            .OrderBy(m => m.Name)
            .Select(m => new MovieListItemVm
            {
                Name = m.Name,
                GenreName = m.Genre!.Name,
                IsAvailable = m.IsAvailable
            })
            .ToListAsync();

    // 6. Nombre de films par genre (GroupBy + Count), y compris les genres SANS film,
    //    trié par effectif décroissant (OrderByDescending), puis par nom.
    //    GroupBy sur Movies ne produit aucun groupe pour un genre vide : on part donc de la liste des
    //    genres et on complète avec 0.
    public async Task<List<GenreCountVm>> GetMovieCountByGenreAsync()
    {
        var counts = await _movies.Query()
            .GroupBy(m => m.GenreId)
            .Select(g => new { GenreId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.GenreId, x => x.Count);

        var genres = await _genres.Query().AsNoTracking().ToListAsync();

        return genres
            .Select(g => new GenreCountVm
            {
                GenreId = g.Id,
                GenreName = g.Name,
                MovieCount = counts.GetValueOrDefault(g.Id)
            })
            .OrderByDescending(x => x.MovieCount)
            .ThenBy(x => x.GenreName)
            .ToList();
    }

    // 7. Filtres OPTIONNELS composés dynamiquement (Where chaîné sur IQueryable), insensibles à la casse
    public Task<List<Movie>> SearchAsync(string? keyword, Guid? genreId, bool onlyAvailable)
    {
        IQueryable<Movie> query = _movies.Query().AsNoTracking().Include(m => m.Genre);

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var k = keyword.Trim().ToLower();
            query = query.Where(m => m.Name.ToLower().Contains(k));
        }
        if (genreId.HasValue)
            query = query.Where(m => m.GenreId == genreId.Value);
        if (onlyAvailable)
            query = query.Where(m => m.IsAvailable);

        return query.OrderBy(m => m.Name).ToListAsync();
    }

    // ---------------- Pages du catalogue ----------------

    // TP2-3 : tri dynamique + pagination (logique déplacée du contrôleur)
    public async Task<PagedResult<Movie>> GetPagedAsync(string? sortOrder, int page, int pageSize)
    {
        IQueryable<Movie> query = _movies.Query().AsNoTracking().Include(m => m.Genre);

        query = sortOrder switch
        {
            "name_desc" => query.OrderByDescending(m => m.Name).ThenBy(m => m.Id),
            "genre" => query.OrderBy(m => m.Genre!.Name).ThenBy(m => m.Name),
            "genre_desc" => query.OrderByDescending(m => m.Genre!.Name).ThenBy(m => m.Name),
            _ => query.OrderBy(m => m.Name).ThenBy(m => m.Id),
        };

        if (pageSize < 1) pageSize = 5;
        int total = await query.CountAsync();
        int totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);

        return new PagedResult<Movie>
        {
            Items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(),
            Page = page, PageSize = pageSize, TotalItems = total, TotalPages = totalPages
        };
    }

    public Task<Movie?> GetDetailsAsync(int id)
        => _movies.Query().AsNoTracking().Include(m => m.Genre).FirstOrDefaultAsync(m => m.Id == id);

    public Task<Movie?> GetByIdAsync(int id) => _movies.GetByIdAsync(id);

    public Task<bool> ExistsAsync(int id) => _movies.Query().AnyAsync(m => m.Id == id);

    // TP3-4.1 : IsAvailable = true à la création (non saisi)
    public async Task CreateAsync(Movie movie)
    {
        movie.IsAvailable = true;
        await _movies.AddAsync(movie);
        await _uow.SaveChangesAsync();
    }

    // On recharge l'entité et on ne modifie que Name et GenreId : un Update(movie) complet
    // écraserait IsAvailable (absent du formulaire).
    public async Task<bool> UpdateAsync(int id, string name, Guid genreId)
    {
        var existing = await _movies.GetByIdAsync(id);
        if (existing == null) return false;
        existing.Name = name;
        existing.GenreId = genreId;
        await _uow.SaveChangesAsync();
        return true;
    }

    public async Task DeleteAsync(int id)
    {
        var movie = await _movies.GetByIdAsync(id);
        if (movie == null) return;
        _movies.Remove(movie);
        await _uow.SaveChangesAsync();
    }

    public Task<List<Genre>> GetGenresAsync()
        => _genres.Query().AsNoTracking().OrderBy(g => g.Name).ToListAsync();
}
