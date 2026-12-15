using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Common.Pagination;
using Feedback.Application.Abstractions;
using Feedback.Application.Contracts;
using Feedback.Domain;
using Feedback.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Feedback.Infrastructure.Repositories;

internal sealed class FeedbackRepository : IFeedbackRepository
{
    private readonly FeedbackDbContext _db;

    public FeedbackRepository(FeedbackDbContext db) => _db = db;

    public async Task AddAsync(CustomerFeedback feedback, CancellationToken cancellationToken) =>
        await _db.Feedback.AddAsync(feedback, cancellationToken);

    public Task<CustomerFeedback?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Feedback.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    public Task<FeedbackDto?> GetDtoByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Feedback.AsNoTracking().Where(f => f.Id == id).Select(ToDto).FirstOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<FeedbackDto>> SearchAsync(FeedbackListQuery query, CancellationToken cancellationToken)
    {
        var feedback = _db.Feedback.AsNoTracking();

        if (query.StoreId.HasValue)
        {
            feedback = feedback.Where(f => f.StoreId == query.StoreId);
        }

        if (query.Category.HasValue)
        {
            feedback = feedback.Where(f => f.Category == query.Category);
        }

        if (query.Sentiment.HasValue)
        {
            feedback = feedback.Where(f => f.Sentiment == query.Sentiment);
        }

        if (query.MinRating.HasValue)
        {
            feedback = feedback.Where(f => f.Rating >= query.MinRating);
        }

        if (query.MaxRating.HasValue)
        {
            feedback = feedback.Where(f => f.Rating <= query.MaxRating);
        }

        if (query.FromUtc.HasValue)
        {
            feedback = feedback.Where(f => f.CreatedAtUtc >= query.FromUtc);
        }

        if (query.ToUtc.HasValue)
        {
            feedback = feedback.Where(f => f.CreatedAtUtc <= query.ToUtc);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            feedback = feedback.Where(f => f.Comment != null && f.Comment.Contains(term));
        }

        feedback = ApplySorting(feedback, query);

        var total = await feedback.CountAsync(cancellationToken);
        var items = await feedback.Skip(query.Skip).Take(query.PageSize).Select(ToDto).ToListAsync(cancellationToken);
        return new PagedResult<FeedbackDto>(items, query.Page, query.PageSize, total);
    }

    private static IQueryable<CustomerFeedback> ApplySorting(IQueryable<CustomerFeedback> feedback, FeedbackListQuery query)
    {
        var ascending = string.Equals(query.SortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        if (string.Equals(query.SortBy, "rating", StringComparison.OrdinalIgnoreCase))
        {
            var byRating = ascending ? feedback.OrderBy(f => f.Rating) : feedback.OrderByDescending(f => f.Rating);
            return byRating.ThenByDescending(f => f.CreatedAtUtc);
        }

        return ascending ? feedback.OrderBy(f => f.CreatedAtUtc) : feedback.OrderByDescending(f => f.CreatedAtUtc);
    }

    public async Task<PagedResult<FeedbackDto>> GetByCustomerAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var feedback = _db.Feedback.AsNoTracking().Where(f => f.CustomerId == customerId);
        var total = await feedback.CountAsync(cancellationToken);
        var items = await feedback
            .OrderByDescending(f => f.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(ToDto)
            .ToListAsync(cancellationToken);
        return new PagedResult<FeedbackDto>(items, page, pageSize, total);
    }

    // Projection keeps queries narrow (no SELECT *, no tracking, single join for the store name).
    private static readonly System.Linq.Expressions.Expression<Func<CustomerFeedback, FeedbackDto>> ToDto = f => new FeedbackDto(
        f.Id, f.CustomerId, f.StoreId, f.Store!.Name, f.Rating, f.Comment, f.Channel, f.VisitDate, f.Category, f.CategorySource,
        f.Sentiment, f.SentimentScore, f.CreatedAtUtc, f.UpdatedAtUtc);
}

internal sealed class StoreRepository : IStoreRepository
{
    private readonly FeedbackDbContext _db;

    public StoreRepository(FeedbackDbContext db) => _db = db;

    public Task<Store?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Stores.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<StoreDto>> GetActiveAsync(CancellationToken cancellationToken) =>
        await _db.Stores.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new StoreDto(s.Id, s.Code, s.Name, s.City))
            .ToListAsync(cancellationToken);
}

internal sealed class CategoryRuleRepository : ICategoryRuleRepository
{
    private readonly FeedbackDbContext _db;

    public CategoryRuleRepository(FeedbackDbContext db) => _db = db;

    public async Task<IReadOnlyList<KeywordRule>> GetActiveRulesAsync(CancellationToken cancellationToken) =>
        await _db.CategoryKeywordRules.AsNoTracking()
            .Where(r => r.IsActive)
            .Select(r => new KeywordRule(r.Category, r.Keyword, r.Weight))
            .ToListAsync(cancellationToken);
}

internal sealed class UnitOfWork : IUnitOfWork
{
    private readonly FeedbackDbContext _db;

    public UnitOfWork(FeedbackDbContext db) => _db = db;

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("The feedback was modified by another user. Please reload and try again.", ErrorCodes.ConcurrencyConflict);
        }
    }
}
