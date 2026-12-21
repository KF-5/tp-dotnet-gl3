using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;

namespace TP_Refait.Data;

// TP4-II.1 / Q6 : troisième contexte, dédié à Identity (base IdentityDb.db).
// Il ne contient que les tables AspNet* : le catalogue et la location ne connaissent pas les comptes.
public class AppIdentityDbContext : IdentityDbContext<ApplicationUser>
{
    public AppIdentityDbContext(DbContextOptions<AppIdentityDbContext> options) : base(options) { }
}
