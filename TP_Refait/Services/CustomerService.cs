using Microsoft.EntityFrameworkCore;
using TP_Refait.Models;
using TP_Refait.Repositories;
using TP_Refait.ViewModels;

namespace TP_Refait.Services;

// TP4-I.1 : CustomerController -> ICustomerService -> IGenericRepository<Customer> -> RentalDbContext
// (les requêtes du TP3-2 sont déplacées ici, sans changement)
public interface ICustomerService
{
    Task<(List<Customer> Customers, string Sql)> GetAllWithMembershipAsync();       // TP3-2 méthode 1
    Task<(List<CustomerListViewModel> Customers, string Sql)> GetListAsync();      // TP3-2 méthode 2
    Task<List<Customer>> GetAllAsync();
    Task<List<MembershipType>> GetMembershipTypesAsync();
    Task CreateAsync(Customer customer);
}

public class CustomerService : ICustomerService
{
    private readonly IGenericRepository<Customer> _customers;
    private readonly IGenericRepository<MembershipType> _memberships;
    private readonly IRentalUnitOfWork _uow;

    public CustomerService(IGenericRepository<Customer> customers,
                           IGenericRepository<MembershipType> memberships,
                           IRentalUnitOfWork uow)
    {
        _customers = customers;
        _memberships = memberships;
        _uow = uow;
    }

    // Méthode 1 : Include (entités complètes)
    public async Task<(List<Customer>, string)> GetAllWithMembershipAsync()
    {
        var query = _customers.Query()
            .AsNoTracking()
            .Include(c => c.MembershipType)
            .OrderBy(c => c.Name);
        return (await query.ToListAsync(), query.ToQueryString());
    }

    // Méthode 2 : Select vers un ViewModel (colonnes utiles seulement)
    public async Task<(List<CustomerListViewModel>, string)> GetListAsync()
    {
        var query = _customers.Query()
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CustomerListViewModel
            {
                Name = c.Name,
                Email = c.Email,
                MembershipName = c.MembershipType!.Name,
                DiscountPercent = c.MembershipType.DiscountPercent
            });
        return (await query.ToListAsync(), query.ToQueryString());
    }

    public Task<List<Customer>> GetAllAsync()
        => _customers.Query().AsNoTracking().OrderBy(c => c.Name).ToListAsync();

    public Task<List<MembershipType>> GetMembershipTypesAsync()
        => _memberships.Query().AsNoTracking().OrderBy(m => m.Id).ToListAsync();

    public async Task CreateAsync(Customer customer)
    {
        await _customers.AddAsync(customer);
        await _uow.SaveChangesAsync();
    }
}
