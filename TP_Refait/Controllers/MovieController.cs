using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TP_Refait.Data;
using TP_Refait.Models;
using TP_Refait.ViewModels;

namespace TP_Refait.Controllers;

public class MovieController : Controller
{
    // TP2-II : le contexte du catalogue est injecté (les films viennent de la base)
    private readonly ApplicationDbContext _db;

    public MovieController(ApplicationDbContext db) => _db = db;

    // TP1-Q5 et Q6 : liste statique de clients
    private static readonly List<Customer> _customers = new()
    {
        new Customer { Id = 1, Name = "Ali" },
        new Customer { Id = 2, Name = "Sarra" },
        new Customer { Id = 3, Name = "Mehdi" },
    };

    // Liste déroulante des genres (TP2-2 : Create/Edit proposent la liste des genres)
    private async Task LoadGenresAsync(int? selectedId = null)
    {
        var genres = await _db.Genres.AsNoTracking().OrderBy(g => g.Name).ToListAsync();
        ViewBag.GenreId = new SelectList(genres, "Id", "Name", selectedId);
    }

    // GET /Movie  ou  /Movie/Index?sortOrder=name_desc&page=2&pageSize=5
    // TP1-Q4 : routage par attributs (deux URL pour la même action)
    // TP2-II : lecture depuis la base ; TP2-2 : nom du genre (Include)
    // TP2-3  : tri dynamique (sortOrder) + pagination (page, pageSize)
    // Order : /Movie est l'URL utilisée pour générer les liens (Order le plus petit)
    [Route("Movie", Order = 0)]
    [Route("Movie/Index", Order = 1)]
    public async Task<IActionResult> Index(string? sortOrder, int page = 1, int pageSize = 5)
    {
        // Paramètres des liens de tri : un 2e clic sur une colonne inverse l'ordre.
        ViewData["CurrentSort"] = sortOrder;
        ViewData["NameSortParm"] = string.IsNullOrEmpty(sortOrder) ? "name_desc" : "";
        ViewData["GenreSortParm"] = sortOrder == "genre" ? "genre_desc" : "genre";

        IQueryable<Movie> query = _db.Movies
            .AsNoTracking()
            .Include(m => m.Genre);   // JOIN Genres : pour afficher le nom du genre

        query = sortOrder switch
        {
            "name_desc" => query.OrderByDescending(m => m.Name).ThenBy(m => m.Id),
            "genre" => query.OrderBy(m => m.Genre!.Name).ThenBy(m => m.Name),
            "genre_desc" => query.OrderByDescending(m => m.Genre!.Name).ThenBy(m => m.Name),
            _ => query.OrderBy(m => m.Name).ThenBy(m => m.Id),
        };

        // Pagination : Skip/Take traduits en LIMIT/OFFSET
        if (pageSize < 1) pageSize = 5;
        int totalItems = await query.CountAsync();
        int totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);

        var movies = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

        ViewData["Page"] = page;
        ViewData["PageSize"] = pageSize;
        ViewData["TotalPages"] = totalPages;
        return View(movies);
    }

    // GET /Movie/Details/1  (TP1-Q7 ; TP2-II : lu depuis la base)
    public async Task<IActionResult> Details(int id)
    {
        var movie = await _db.Movies.AsNoTracking()
                                    .Include(m => m.Genre)
                                    .FirstOrDefaultAsync(m => m.Id == id);
        if (movie == null) return NotFound();
        return View(movie);
    }

    // GET /Movie/Create  (TP2-2)
    public async Task<IActionResult> Create()
    {
        await LoadGenresAsync();
        return View();
    }

    // POST /Movie/Create  (TP2-2) : [Bind] limite les champs acceptés (sur-postage)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Name,GenreId")] Movie movie)
    {
        if (!ModelState.IsValid)
        {
            await LoadGenresAsync(movie.GenreId);
            return View(movie);
        }

        _db.Movies.Add(movie);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    // GET /Movie/Edit/1  (TP2-2 ; route par attribut conservée depuis TP1-Q4)
    [HttpGet("Movie/Edit/{id:int}")]
    public async Task<IActionResult> Edit(int id)
    {
        var movie = await _db.Movies.FindAsync(id);
        if (movie == null) return NotFound();

        await LoadGenresAsync(movie.GenreId);
        return View(movie);
    }

    // POST /Movie/Edit/1  (TP2-2)
    [HttpPost("Movie/Edit/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,Name,GenreId")] Movie movie)
    {
        if (id != movie.Id) return NotFound();

        if (!ModelState.IsValid)
        {
            await LoadGenresAsync(movie.GenreId);
            return View(movie);
        }

        // On recharge l'entité et on ne modifie que les champs du formulaire.
        // _db.Update(movie) écraserait IsAvailable (absent du formulaire) avec true.
        var existing = await _db.Movies.FindAsync(id);
        if (existing == null) return NotFound();

        existing.Name = movie.Name;
        existing.GenreId = movie.GenreId;
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    // GET /Movie/Delete/1 : page de confirmation (TP2-2)
    public async Task<IActionResult> Delete(int id)
    {
        var movie = await _db.Movies.AsNoTracking()
                                    .Include(m => m.Genre)
                                    .FirstOrDefaultAsync(m => m.Id == id);
        if (movie == null) return NotFound();
        return View(movie);
    }

    // POST /Movie/Delete/1 : suppression (TP2-2)
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var movie = await _db.Movies.FindAsync(id);
        if (movie != null)
        {
            _db.Movies.Remove(movie);
            await _db.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }

    // TP1-Q1 à Q4 : /Movie/released/2020/03  ou  /Movie/released/2020
    //   Q2 : "?" sur month + int? month -> mois optionnel
    //   Q3 : {year:int:length(4)} et {month:int:range(1,12)}
    //   Q4 : routage par attribut (version conventionnelle en commentaire dans Program.cs)
    [Route("Movie/released/{year:int:length(4)}/{month:int:range(1,12)?}")]
    public IActionResult ByRelease(int year, int? month)
    {
        return Content(month is null
            ? $"ByRelease : year={year}"
            : $"ByRelease : year={year}, month={month}");
    }

    // GET /Movie/MovieCustomers/1
    // TP1-Q5 : un film + la liste des clients dans une seule vue (MovieCustomerViewModel).
    // Depuis le TP2, le film est lu dans la base.
    public async Task<IActionResult> MovieCustomers(int id)
    {
        var movie = await _db.Movies.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id);
        if (movie == null) return NotFound();

        var vm = new MovieCustomerViewModel
        {
            Movie = movie,
            Customers = _customers
        };
        return View(vm);
    }

    // GET /Movie/CustomerDetails/2
    // TP1-Q6 : recherche dans la liste statique, nom via Content() ou « Client introuvable »
    public IActionResult CustomerDetails(int id)
    {
        var customer = _customers.FirstOrDefault(c => c.Id == id);
        if (customer == null) return Content("Client introuvable");
        return Content(customer.Name);
    }
}
