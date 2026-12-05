using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TP_Refait.Data;
using TP_Refait.Models;
using TP_Refait.ViewModels;

namespace TP_Refait.Controllers;

// TP3-2 : clients (contexte de location injecté)
public class CustomerController : Controller
{
    private readonly RentalDbContext _db;

    public CustomerController(RentalDbContext db) => _db = db;

    // GET /Customer : méthode 1, Include (entités complètes Customer + MembershipType)
    public async Task<IActionResult> Index()
    {
        var query = _db.Customers
            .AsNoTracking()
            .Include(c => c.MembershipType)
            .OrderBy(c => c.Name);

        ViewBag.Sql = query.ToQueryString();   // TP3-2 : SQL généré, affiché dans la vue
        var customers = await query.ToListAsync();
        return View(customers);
    }

    // GET /Customer/IndexSelect : méthode 2, Select vers un ViewModel (colonnes utiles seulement)
    public async Task<IActionResult> IndexSelect()
    {
        var query = _db.Customers
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CustomerListViewModel
            {
                Name = c.Name,
                Email = c.Email,
                MembershipName = c.MembershipType!.Name,
                DiscountPercent = c.MembershipType.DiscountPercent
            });

        ViewBag.Sql = query.ToQueryString();
        var customers = await query.ToListAsync();
        return View(customers);
    }

    // GET /Customer/Create (code de l'énoncé)
    public IActionResult Create()
    {
        LoadMemberships();
        return View();
    }

    // POST /Customer/Create (code de l'énoncé)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(Customer c)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.Memberships = _db.MembershipTypes.AsNoTracking().Select(m => new SelectListItem { Text = m.Name, Value = m.Id.ToString() }).ToList();

            // TP3-2 : toutes les erreurs du ModelState (liaison + validation) dans une liste
            ViewBag.Errors = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .ToList();

            return View(c);
        }

        _db.Customers.Add(c);
        _db.SaveChanges();
        return RedirectToAction(nameof(Index));
    }

    private void LoadMemberships()
    {
        ViewBag.Memberships = _db.MembershipTypes
            .AsNoTracking()
            .Select(m => new SelectListItem { Text = m.Name, Value = m.Id.ToString() })
            .ToList();
    }
}
