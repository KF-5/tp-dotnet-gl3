using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TP_Refait.Models;
using TP_Refait.Services;

namespace TP_Refait.Controllers;

// TP4-II.4 : « Louer un film » et « Mes locations » réservés aux utilisateurs authentifiés.
// Anonyme -> 302 vers /Identity/Account/Login?ReturnUrl=...
[Authorize]
public class RentalController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IUserCustomerService _userCustomers;
    private readonly IRentalService _rentalService;
    private readonly IMovieService _movieService;

    public RentalController(UserManager<ApplicationUser> userManager, IUserCustomerService userCustomers,
                            IRentalService rentalService, IMovieService movieService)
    {
        _userManager = userManager;
        _userCustomers = userCustomers;
        _rentalService = rentalService;
        _movieService = movieService;
    }

    // Client de l'utilisateur courant. Q8 : créé ici s'il manque (inscription interrompue).
    private async Task<int?> CurrentCustomerIdAsync()
        => await _userCustomers.GetCustomerIdAsync(_userManager.GetUserId(User));   // II.5.1

    // POST /Rental/Louer/5  (TP4-II.5)
    [HttpPost("Rental/Louer/{movieId:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Louer(int movieId)
    {
        var customerId = await CurrentCustomerIdAsync();
        if (customerId == null) return Challenge();

        // II.5.2 : le film doit exister...
        if (!await _movieService.ExistsAsync(movieId)) return NotFound();

        // ...et être disponible ; II.5.3 : Rental (RentalDb) + IsAvailable = false (CinemaDb), dans le service
        var error = await _rentalService.RentAsync(movieId, customerId.Value);
        if (error != null)
        {
            TempData["Error"] = error;                 // TP4-III.5 : refus avec message métier
            return RedirectToAction("Details", "Movie", new { id = movieId });
        }

        TempData["Success"] = "Location enregistrée.";
        return RedirectToAction(nameof(MesLocations)); // II.5.4
    }

    // GET /Rental/MesLocations : UNIQUEMENT les locations de l'utilisateur courant
    public async Task<IActionResult> MesLocations()
    {
        var customerId = await CurrentCustomerIdAsync();
        if (customerId == null) return Challenge();
        return View(await _rentalService.GetRentalHistoryAsync(customerId.Value));
    }

    // GET /Rental/Details/12  (TP4-Q11)
    // Le contrôle de propriété est fait dans le service (Id ET CustomerId de l'utilisateur courant) :
    // la location d'un autre client donne 404, comme une location inexistante.
    public async Task<IActionResult> Details(int id)
    {
        var customerId = await CurrentCustomerIdAsync();
        if (customerId == null) return Challenge();

        var rental = await _rentalService.GetRentalDetailsAsync(id, customerId.Value);
        if (rental == null) return NotFound();
        return View(rental);
    }
}
