using TP_Refait.Data;

namespace TP_Refait.Repositories;

// TP4-Q2 : SaveChangesAsync n'est ni dans le repository (chaque Add ferait sa propre transaction et on
// ne pourrait plus grouper plusieurs opérations) ni éparpillé dans le service sous forme de DbContext :
// il est dans une unité de travail, une par contexte (une par base, donc une transaction par base).
// Le service décide QUAND valider. Repositories et unité de travail sont Scoped : ils partagent la
// même instance de DbContext pendant une requête.
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface ICatalogUnitOfWork : IUnitOfWork { }

public interface IRentalUnitOfWork : IUnitOfWork { }

public class CatalogUnitOfWork(ApplicationDbContext db) : ICatalogUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

public class RentalUnitOfWork(RentalDbContext db) : IRentalUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
