using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;
using TP_Refait.Repositories;

namespace TP_Refait.Services;

// TP4-II.2 / Q8 : lien entre le compte (IdentityDb.db) et le Customer (RentalDb.db).
//
// Deux écritures dans deux bases : pas de transaction commune. Stratégie retenue : création
// IDEMPOTENTE et PARESSEUSE (« réparation à la demande »), appelée :
//   1) juste après l'inscription (cas normal : le client est créé tout de suite) ;
//   2) à chaque action qui a besoin du client (Louer, Mes locations, Details) : si l'étape 1 a échoué,
//      ou si la mise à jour de CustomerId a échoué, le lien est réparé ici, sans intervention.
// Idempotence : avant de créer un Customer, on cherche celui qui porte déjà l'e-mail de l'utilisateur
// (cas « client créé mais CustomerId non enregistré ») : jamais de doublon, jamais d'orphelin définitif.
public interface IUserCustomerService
{
    Task<int> EnsureCustomerAsync(ApplicationUser user);
    Task<int?> GetCustomerIdAsync(string? userId);
}

public class UserCustomerService : IUserCustomerService
{
    public const int DefaultMembershipTypeId = 1;   // « Standard » (seed TP3)

    private readonly UserManager<ApplicationUser> _users;
    private readonly IGenericRepository<Customer> _customers;
    private readonly IRentalUnitOfWork _rentalUow;

    public UserCustomerService(UserManager<ApplicationUser> users,
                               IGenericRepository<Customer> customers,
                               IRentalUnitOfWork rentalUow)
    {
        _users = users;
        _customers = customers;
        _rentalUow = rentalUow;
    }

    public async Task<int> EnsureCustomerAsync(ApplicationUser user)
    {
        // Lien déjà posé et valide
        if (user.CustomerId is int id && await _customers.Query().AnyAsync(c => c.Id == id))
            return id;

        // Client déjà créé lors d'une tentative précédente (lien non enregistré) : on le réutilise
        var customer = await _customers.Query().FirstOrDefaultAsync(c => c.Email == user.Email);
        if (customer == null)
        {
            // II.2 : nom du client = e-mail
            customer = new Customer
            {
                Name = user.Email ?? user.UserName ?? user.Id,
                Email = user.Email,
                MembershipTypeId = DefaultMembershipTypeId
            };
            await _customers.AddAsync(customer);
            await _rentalUow.SaveChangesAsync();          // écriture 2 : RentalDb.db
        }

        user.CustomerId = customer.Id;
        var result = await _users.UpdateAsync(user);      // écriture 3 : IdentityDb.db
        if (!result.Succeeded)
            throw new InvalidOperationException("Lien utilisateur-client non enregistré : "
                + string.Join(" ", result.Errors.Select(e => e.Description)));
        return customer.Id;
    }

    public async Task<int?> GetCustomerIdAsync(string? userId)
    {
        if (userId == null) return null;
        var user = await _users.FindByIdAsync(userId);
        if (user == null) return null;
        return await EnsureCustomerAsync(user);
    }
}
