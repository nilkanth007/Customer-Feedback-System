using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Common.Pagination;
using Identity.Application.Abstractions;
using Identity.Domain;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Repositories;

internal sealed class UserRepository : IUserRepository
{
    private readonly IdentityDbContext _db;

    public UserRepository(IdentityDbContext db) => _db = db;

    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> GetByEmailHashAsync(string emailHash, CancellationToken cancellationToken) =>
        _db.Users.FirstOrDefaultAsync(u => u.EmailHash == emailHash, cancellationToken);

    public Task<bool> ExistsByEmailHashAsync(string emailHash, CancellationToken cancellationToken) =>
        _db.Users.AsNoTracking().AnyAsync(u => u.EmailHash == emailHash, cancellationToken);

    public async Task<PagedResult<User>> GetPagedAsync(int page, int pageSize, string? role, CancellationToken cancellationToken)
    {
        var query = _db.Users.AsNoTracking();
        if (role is not null)
        {
            query = query.Where(u => u.Role == role);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(u => u.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<User>(items, page, pageSize, total);
    }

    public async Task AddAsync(User user, CancellationToken cancellationToken) => await _db.Users.AddAsync(user, cancellationToken);
}

internal sealed class RefreshTokenRepository : IRefreshTokenRepository
{
    private readonly IdentityDbContext _db;

    public RefreshTokenRepository(IdentityDbContext db) => _db = db;

    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<RefreshToken>> GetActiveForUserAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken) =>
        await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null && t.ExpiresAtUtc > nowUtc)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(RefreshToken token, CancellationToken cancellationToken) => await _db.RefreshTokens.AddAsync(token, cancellationToken);
}

internal sealed class UnitOfWork : IUnitOfWork
{
    private readonly IdentityDbContext _db;

    public UnitOfWork(IdentityDbContext db) => _db = db;

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConflictException($"The record was modified by another request. Please retry. ({ex.Entries.Count} entries)", ErrorCodes.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UX_Users_EmailHash", StringComparison.Ordinal) == true)
        {
            throw new ConflictException("An account with this email already exists.", ErrorCodes.EmailAlreadyRegistered);
        }
    }
}
