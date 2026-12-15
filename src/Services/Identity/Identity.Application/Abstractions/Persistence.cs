using BuildingBlocks.Common.Pagination;
using Identity.Domain;

namespace Identity.Application.Abstractions;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<User?> GetByEmailHashAsync(string emailHash, CancellationToken cancellationToken);

    Task<bool> ExistsByEmailHashAsync(string emailHash, CancellationToken cancellationToken);

    Task<PagedResult<User>> GetPagedAsync(int page, int pageSize, string? role, CancellationToken cancellationToken);

    Task AddAsync(User user, CancellationToken cancellationToken);
}

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task<IReadOnlyList<RefreshToken>> GetActiveForUserAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken);

    Task AddAsync(RefreshToken token, CancellationToken cancellationToken);
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
