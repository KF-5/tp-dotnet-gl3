using System.Linq.Expressions;

namespace TP_Refait.Repositories;

// TP4-I.2 : repository générique (accès aux données uniquement, pas de règle métier)
public interface IGenericRepository<T> where T : class
{
    Task<List<T>> GetAllAsync();
    Task<T?> GetByIdAsync(object id);
    Task<List<T>> FindAsync(Expression<Func<T, bool>> predicate);
    Task AddAsync(T entity);
    void Update(T entity);
    void Remove(T entity);

    // TP4-I.5 : IQueryable pour que la couche Service compose ses requêtes LINQ
    IQueryable<T> Query();
}
