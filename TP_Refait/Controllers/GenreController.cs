using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TP_Refait.Data;
using TP_Refait.Models;

namespace TP_Refait.Controllers;

// TP2-II : GenreController, contexte injecté explicitement (code de l'énoncé)
public class GenreController : Controller
{
    private readonly ApplicationDbContext _db;

    public GenreController(ApplicationDbContext db) => _db = db;

    public async Task<IActionResult> Index()
        => View(await _db.Genres.AsNoTracking().ToListAsync());

    public IActionResult Create() => View();

    // [ValidateAntiForgeryToken] : protection CSRF ; [Bind("Name")] : protection contre le sur-postage
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Name")] Genre genre)
    {
        if (!ModelState.IsValid) return View(genre);

        _db.Genres.Add(genre);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }
}
