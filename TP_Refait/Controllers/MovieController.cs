using Microsoft.AspNetCore.Mvc;
using TP_Refait.Models;
using TP_Refait.ViewModels;

namespace TP_Refait.Controllers;

public class MovieController : Controller
{
    // TP1-Q7 : films de la maquette (liste + détails).
    // (Au départ, l'énoncé utilisait "Movie 2", "Movie 3", "Movie 4" : voir docs/TP1.md.)
    private static readonly List<Movie> _movies = new()
    {
        new Movie { Id = 1, Name = "Inception" },
        new Movie { Id = 2, Name = "The Matrix" },
        new Movie { Id = 3, Name = "Interstellar" },
        new Movie { Id = 4, Name = "Blade Runner 2049" },
    };

    // TP1-Q5 et Q6 : liste statique de clients
    private static readonly List<Customer> _customers = new()
    {
        new Customer { Id = 1, Name = "Ali" },
        new Customer { Id = 2, Name = "Sarra" },
        new Customer { Id = 3, Name = "Mehdi" },
    };

    // GET /Movie  ou  /Movie/Index
    // TP1-Q4 : routage par attributs (deux URL pour la même action)
    [Route("Movie")]
    [Route("Movie/Index")]
    public IActionResult Index()
    {
        return View(_movies);
    }

    // GET /Movie/Details/1  (TP1-Q7 : page de détails, routage conventionnel "default")
    public IActionResult Details(int id)
    {
        var movie = _movies.FirstOrDefault(m => m.Id == id);
        if (movie == null) return NotFound();
        return View(movie);
    }

    // GET /Movie/Edit/1
    // TP1-V : action avec paramètre id ; TP1-Q4 : routage par attribut
    [Route("Movie/Edit/{id:int}")]
    public IActionResult Edit(int id)
    {
        return Content("Test Id" + id);
    }

    // TP1-Q1 : /Movie/released/2020/03 -> ByRelease(year, month)
    // TP1-Q2 : sans le "?" sur month, /Movie/released/2020 donne 404 ;
    //          "{month?}" + "int? month" rend le mois optionnel.
    // TP1-Q3 : contraintes {year:int:length(4)} et {month:int:range(1,12)}
    // TP1-Q4 : routage par attribut (la version conventionnelle est dans Program.cs, en commentaire)
    [Route("Movie/released/{year:int:length(4)}/{month:int:range(1,12)?}")]
    public IActionResult ByRelease(int year, int? month)
    {
        return Content(month is null
            ? $"ByRelease : year={year}"
            : $"ByRelease : year={year}, month={month}");
    }

    // GET /Movie/MovieCustomers/1
    // TP1-Q5 : un film + la liste des clients, dans une seule vue, via MovieCustomerViewModel
    public IActionResult MovieCustomers(int id)
    {
        var movie = _movies.FirstOrDefault(m => m.Id == id);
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
        return Content(customer.Name ?? "");
    }
}
