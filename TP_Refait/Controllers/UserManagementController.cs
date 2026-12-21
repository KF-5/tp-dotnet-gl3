using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TP_Refait.Data;
using TP_Refait.Models;
using TP_Refait.ViewModels;

namespace TP_Refait.Controllers;

// TP4-II.4 : liste des utilisateurs (e-mail, ville), rôle Admin uniquement.
// Passe par UserManager (pas par AppIdentityDbContext).
[Authorize(Roles = IdentitySeeder.AdminRole)]
public class UserManagementController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;

    public UserManagementController(UserManager<ApplicationUser> userManager) => _userManager = userManager;

    public async Task<IActionResult> Index()
    {
        var users = await _userManager.Users
            .OrderBy(u => u.Email)
            .Select(u => new UserListItemVm { Email = u.Email ?? "", City = u.City, CustomerId = u.CustomerId })
            .ToListAsync();
        return View(users);
    }
}
