using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace TP_Refait.Repositories;

// TP4-I.2 : implémentation EF Core (DbContext + DbSet<T>).
//
// TP4-Q1 : la 1re version recevait "DbContext context" dans son constructeur. Le conteneur ne connaît
// que ApplicationDbContext et RentalDbContext (AddDbContext<TContext> enregistre le type concret, pas
// la classe de base DbContext) -> InvalidOperationException « Unable to resolve service for type
// 'Microsoft.EntityFrameworkCore.DbContext' ». Et même s'il connaissait DbContext, il ne saurait pas
// LEQUEL des deux contextes donner : Movie est dans le catalogue, Rental dans la location.
//
// Solution retenue : chaque contexte est aussi exposé comme DbContext (Program.cs), le repository
// reçoit les deux et garde celui dont le MODÈLE contient le type T. L'enregistrement de l'énoncé
// (typeof(IGenericRepository<>), typeof(GenericRepository<>)) reste inchangé, et les services n'ont pas
// à savoir dans quelle base vit une entité. Voir docs/TP4.md (comparaison avec GenericRepository<TContext, T>).
public class GenericRepository<T> : IGenericRepository<T> where T : class
{
    protected readonly DbContext Context;
    protected readonly DbSet<T> Set;

    public GenericRepository(IEnumerable<DbContext> contexts)
    {
        var owners = contexts.Where(c => c.Model.FindEntityType(typeof(T)) != null).ToList();
        Context = owners.Count switch
        {
            1 => owners[0],
            0 => throw new InvalidOperationException(
                $"Aucun DbContext enregistré ne contient l'entité {typeof(T).Name}."),
            _ => throw new InvalidOperationException(
                $"L'entité {typeof(T).Name} est déclarée dans plusieurs DbContext : " +
                string.Join(", ", owners.Select(o => o.GetType().Name)) + "."),
        };
        Set = Context.Set<T>();
    }

    public Task<List<T>> GetAllAsync() => Set.ToListAsync();

    public async Task<T?> GetByIdAsync(object id) => await Set.FindAsync(id);

    public Task<List<T>> FindAsync(Expression<Func<T, bool>> predicate) => Set.Where(predicate).ToListAsync();

    // TP4-Q2 : aucune méthode n'appelle SaveChangesAsync. C'est l'unité de travail (IUnitOfWork),
    // appelée par le service, qui valide l'ensemble des modifications en une seule fois.
    public async Task AddAsync(T entity) => await Set.AddAsync(entity);

    public void Update(T entity) => Set.Update(entity);

    public void Remove(T entity) => Set.Remove(entity);

    public IQueryable<T> Query() => Set;
}
