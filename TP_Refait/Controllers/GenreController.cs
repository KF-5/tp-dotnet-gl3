using Microsoft.AspNetCore.Mvc;
using TP_Refait.Models;
using TP_Refait.Services;

namespace TP_Refait.Controllers;

// TP2-II : GenreController.
// TP4-I.1 : plus de DbContext ici ; le contrôleur ne parle qu'à IGenreService.
public class GenreController : Controller
{
    private readonly IGenreService _genres;

    public GenreController(IGenreService genres) => _genres = genres;

    public async Task<IActionResult> Index()
        => View(await _genres.GetAllAsync());

    public IActionResult Create() => View();

    // [ValidateAntiForgeryToken] : protection CSRF ; [Bind("Name")] : protection contre le sur-postage
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Name")] Genre genre)
    {
        if (!ModelState.IsValid) return View(genre);

        await _genres.CreateAsync(genre);
        return RedirectToAction(nameof(Index));
    }
}
