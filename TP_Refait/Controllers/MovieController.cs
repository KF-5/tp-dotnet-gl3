using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using TP_Refait.Models;
using TP_Refait.Services;
using TP_Refait.ViewModels;

namespace TP_Refait.Controllers;

// TP4-I.1 : Controller -> Service -> Repository -> DbContext.
// Le contrôleur ne référence plus aucun DbContext ni IMongoDatabase : il ne connaît que des services.
public class MovieController : Controller
{
    private readonly IMovieService _movieService;
    private readonly IRentalService _rentalService;     // TP3-4.1 : location sur deux bases
    private readonly IReviewService _reviewService;     // TP3-5  : avis (MongoDB)
    private readonly ICustomerService _customerService; // TP3-4.1 : clients pour le bouton « Louer »

    public MovieController(IMovieService movieService, IRentalService rentalService,
                           IReviewService reviewService, ICustomerService customerService)
    {
        _movieService = movieService;
        _rentalService = rentalService;
        _reviewService = reviewService;
        _customerService = customerService;
    }

    // TP1-Q5 et Q6 : liste statique de clients
    private static readonly List<Customer> _customers = new()
    {
        new Customer { Id = 1, Name = "Ali" },
        new Customer { Id = 2, Name = "Sarra" },
        new Customer { Id = 3, Name = "Mehdi" },
    };

    // Liste déroulante des genres (TP2-2 : Create/Edit proposent la liste des genres)
    private async Task LoadGenresAsync(Guid? selectedId = null)
    {
        ViewBag.GenreId = new SelectList(await _movieService.GetGenresAsync(), "Id", "Name", selectedId);
    }

    // GET /Movie  ou  /Movie/Index?sortOrder=name_desc&page=2&pageSize=5
    // TP1-Q4 : routage par attributs (deux URL pour la même action)
    // TP2-3  : tri dynamique + pagination ; TP4 : la requête est dans MovieService.GetPagedAsync
    // Order : /Movie est l'URL utilisée pour générer les liens (Order le plus petit)
    [Route("Movie", Order = 0)]
    [Route("Movie/Index", Order = 1)]
    public async Task<IActionResult> Index(string? sortOrder, int page = 1, int pageSize = 5)
    {
        // Paramètres des liens de tri : un 2e clic sur une colonne inverse l'ordre.
        ViewData["CurrentSort"] = sortOrder;
        ViewData["NameSortParm"] = string.IsNullOrEmpty(sortOrder) ? "name_desc" : "";
        ViewData["GenreSortParm"] = sortOrder == "genre" ? "genre_desc" : "genre";

        var result = await _movieService.GetPagedAsync(sortOrder, page, pageSize);

        ViewData["Page"] = result.Page;
        ViewData["PageSize"] = result.PageSize;
        ViewData["TotalPages"] = result.TotalPages;
        return View(result.Items);
    }

    // GET /Movie/Details/1  (TP1-Q7 ; TP3-5 : film (SQL) + avis et note moyenne (MongoDB))
    public async Task<IActionResult> Details(int id)
    {
        var movie = await _movieService.GetDetailsAsync(id);
        if (movie == null) return NotFound();

        // TP3-4.1 : liste des clients (base de location) pour le formulaire « Louer »
        ViewBag.Customers = new SelectList(await _customerService.GetAllAsync(), "Id", "Name");

        var vm = new MovieDetailsViewModel
        {
            Movie = movie,
            Reviews = await _reviewService.GetByMovieAsync(id),
            AverageRating = await _reviewService.GetAverageRatingAsync(id)
        };
        return View(vm);
    }

    // POST /Movie/Rent/1  (TP3-4.1 : jeton anti-falsification, appel du service de location)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Rent(int id, int customerId)
    {
        var error = await _rentalService.RentAsync(id, customerId);
        if (error != null)
            TempData["Error"] = error;       // affiché dans la vue Details
        return RedirectToAction(nameof(Details), new { id });
    }

    // POST /Movie/AddReview/1  (TP3-5 : formulaire « Donner un avis » ; règles dans IReviewService)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddReview(int id, int rating, string? comment,
                                               string? tags, bool spoiler, string? language)
    {
        if (!await _movieService.ExistsAsync(id)) return NotFound();

        var error = await _reviewService.AddAsync(id, rating, comment, tags, spoiler, language);
        if (error != null)
            TempData["Error"] = error;
        return RedirectToAction(nameof(Details), new { id });
    }

    // GET /Movie/Create  (TP2-2)
    public async Task<IActionResult> Create()
    {
        await LoadGenresAsync();
        return View();
    }

    // POST /Movie/Create  (TP2-2 : [Bind] contre le sur-postage ; TP3-4.1 : validation, CSRF)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Name,GenreId")] Movie movie)
    {
        if (!ModelState.IsValid)
        {
            await LoadGenresAsync(movie.GenreId);
            return View(movie);
        }

        await _movieService.CreateAsync(movie);   // IsAvailable = true dans le service
        return RedirectToAction(nameof(Index));
    }

    // GET /Movie/Edit/1  (TP2-2 ; route par attribut conservée depuis TP1-Q4)
    [HttpGet("Movie/Edit/{id:int}")]
    public async Task<IActionResult> Edit(int id)
    {
        var movie = await _movieService.GetByIdAsync(id);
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

        if (!await _movieService.UpdateAsync(id, movie.Name, movie.GenreId)) return NotFound();
        return RedirectToAction(nameof(Index));
    }

    // GET /Movie/Delete/1 : page de confirmation (TP2-2)
    public async Task<IActionResult> Delete(int id)
    {
        var movie = await _movieService.GetDetailsAsync(id);
        if (movie == null) return NotFound();
        return View(movie);
    }

    // POST /Movie/Delete/1 : suppression (TP2-2)
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        await _movieService.DeleteAsync(id);
        return RedirectToAction(nameof(Index));
    }

    // TP1-Q1 à Q4 : /Movie/released/2020/03  ou  /Movie/released/2020
    [Route("Movie/released/{year:int:length(4)}/{month:int:range(1,12)?}")]
    public IActionResult ByRelease(int year, int? month)
    {
        return Content(month is null
            ? $"ByRelease : year={year}"
            : $"ByRelease : year={year}, month={month}");
    }

    // GET /Movie/MovieCustomers/1
    // TP1-Q5 : un film + la liste des clients dans une seule vue (MovieCustomerViewModel).
    public async Task<IActionResult> MovieCustomers(int id)
    {
        var movie = await _movieService.GetDetailsAsync(id);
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
