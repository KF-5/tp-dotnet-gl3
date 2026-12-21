using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TP_Refait.Data;
using TP_Refait.Models;
using TP_Refait.Services;

namespace TP_Refait.Controllers;

// TP2-II : GenreController.
// TP4-I.1 : plus de DbContext ici ; le contrôleur ne parle qu'à IGenreService.
// TP4-II.4 : création, édition, suppression réservées au rôle Admin (attribut sur la classe) ;
//            Edit et Delete ajoutés car la règle II.4 les cite (n'existaient pas au TP2).
[Authorize(Roles = IdentitySeeder.AdminRole)]
public class GenreController : Controller
{
    private readonly IGenreService _genres;

    public GenreController(IGenreService genres) => _genres = genres;

    [AllowAnonymous]   // consultation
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

    public async Task<IActionResult> Edit(Guid id)
    {
        var genre = await _genres.GetByIdAsync(id);
        return genre == null ? NotFound() : View(genre);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, [Bind("Id,Name")] Genre genre)
    {
        if (id != genre.Id) return NotFound();
        if (!ModelState.IsValid) return View(genre);

        return await _genres.UpdateAsync(id, genre.Name) ? RedirectToAction(nameof(Index)) : NotFound();
    }

    public async Task<IActionResult> Delete(Guid id)
    {
        var genre = await _genres.GetByIdAsync(id);
        if (genre == null) return NotFound();
        ViewBag.CanDelete = await _genres.CanDeleteGenreAsync(id);   // TP4-I.5 n°8
        return View(genre);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(Guid id)
    {
        if (!await _genres.DeleteAsync(id))
        {
            TempData["Error"] = "Ce genre contient des films : suppression impossible.";
            return RedirectToAction(nameof(Delete), new { id });
        }
        return RedirectToAction(nameof(Index));
    }
}
