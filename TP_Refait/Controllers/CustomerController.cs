using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using TP_Refait.Models;
using TP_Refait.Services;

namespace TP_Refait.Controllers;

// TP3-2 : clients.
// TP4-II.4 : données personnelles des clients -> rôle Admin (non listé dans le tableau II.4, voir docs/TP4.md).
// TP4-I.1 : plus de RentalDbContext ici ; les requêtes sont dans ICustomerService.
[Microsoft.AspNetCore.Authorization.Authorize(Roles = TP_Refait.Data.IdentitySeeder.AdminRole)]
public class CustomerController : Controller
{
    private readonly ICustomerService _customers;

    public CustomerController(ICustomerService customers) => _customers = customers;

    // GET /Customer : méthode 1, Include (entités complètes Customer + MembershipType)
    public async Task<IActionResult> Index()
    {
        var (customers, sql) = await _customers.GetAllWithMembershipAsync();
        ViewBag.Sql = sql;   // TP3-2 : SQL généré, affiché dans la vue
        return View(customers);
    }

    // GET /Customer/IndexSelect : méthode 2, Select vers un ViewModel (colonnes utiles seulement)
    public async Task<IActionResult> IndexSelect()
    {
        var (customers, sql) = await _customers.GetListAsync();
        ViewBag.Sql = sql;
        return View(customers);
    }

    // GET /Customer/Create
    public async Task<IActionResult> Create()
    {
        await LoadMembershipsAsync();
        return View();
    }

    // POST /Customer/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Customer c)
    {
        if (!ModelState.IsValid)
        {
            await LoadMembershipsAsync();

            // TP3-2 : toutes les erreurs du ModelState (liaison + validation) dans une liste
            ViewBag.Errors = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .ToList();

            return View(c);
        }

        await _customers.CreateAsync(c);
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadMembershipsAsync()
    {
        ViewBag.Memberships = (await _customers.GetMembershipTypesAsync())
            .Select(m => new SelectListItem { Text = m.Name, Value = m.Id.ToString() })
            .ToList();
    }
}
