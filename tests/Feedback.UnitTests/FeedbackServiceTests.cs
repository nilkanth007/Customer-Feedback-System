using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Common.Sanitization;
using BuildingBlocks.Common.Security;
using BuildingBlocks.Contracts;
using Feedback.Application.Abstractions;
using Feedback.Application.Categorization;
using Feedback.Application.Contracts;
using Feedback.Application.Services;
using Feedback.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using TestSupport;

namespace Feedback.UnitTests;

public class FeedbackServiceTests
{
    private readonly Mock<IFeedbackRepository> _feedback = new();
    private readonly Mock<IStoreRepository> _stores = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IIntegrationEventOutbox> _outbox = new();
    private readonly Mock<IFeedbackCategorizer> _categorizer = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly Guid _customerId = Guid.NewGuid();
    private readonly Store _store = Store.Create("STR-1", "Main Store", "Pune");

    public FeedbackServiceTests()
    {
        _currentUser.Setup(u => u.RequireUserId()).Returns(_customerId);
        _currentUser.SetupGet(u => u.UserId).Returns(_customerId);
        _stores.Setup(s => s.GetByIdAsync(_store.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_store);
        _categorizer.Setup(c => c.CategorizeAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CategorizationResult(FeedbackCategory.StaffBehaviour, 0.9m, ["rude"]));
    }

    private FeedbackService CreateService() => new(
        _feedback.Object, _stores.Object, _unitOfWork.Object, _outbox.Object, _categorizer.Object, new LexiconSentimentAnalyzer(),
        new HtmlInputSanitizer(), _currentUser.Object, new FakeTimeProvider(), NullLogger<FeedbackService>.Instance);

    [Fact]
    public async Task Submit_sanitizes_classifies_saves_and_enqueues_event()
    {
        CustomerFeedback? saved = null;
        _feedback.Setup(f => f.AddAsync(It.IsAny<CustomerFeedback>(), It.IsAny<CancellationToken>()))
            .Callback<CustomerFeedback, CancellationToken>((f, _) => saved = f);

        var dto = await CreateService().SubmitAsync(
            new SubmitFeedbackRequest(_store.Id, 1, "The cashier was <b>rude</b><script>x()</script>", FeedbackChannel.InStore, null, null),
            CancellationToken.None);

        Assert.NotNull(saved);
        Assert.Equal("The cashier was rude", saved!.Comment);
        Assert.Equal(_customerId, saved.CustomerId);
        Assert.Equal(FeedbackCategory.StaffBehaviour, dto.Category);
        Assert.Equal(Sentiment.Negative, dto.Sentiment);
        Assert.Equal("Main Store", dto.StoreName);
        _outbox.Verify(o => o.Enqueue(
            It.Is<FeedbackSubmittedEvent>(e => e.FeedbackId == saved.Id && e.StoreName == "Main Store" && e.Category == "StaffBehaviour"),
            EventRoutingKeys.FeedbackSubmitted), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Submit_uses_customer_category_hint_when_given()
    {
        var dto = await CreateService().SubmitAsync(
            new SubmitFeedbackRequest(_store.Id, 4, "rude", FeedbackChannel.Online, null, FeedbackCategory.Pricing), CancellationToken.None);

        Assert.Equal(FeedbackCategory.Pricing, dto.Category);
    }

    [Fact]
    public async Task Submit_truncates_long_comment_in_event_excerpt()
    {
        var longComment = new string('a', 500);

        await CreateService().SubmitAsync(new SubmitFeedbackRequest(_store.Id, 3, longComment, FeedbackChannel.Online, null, null), CancellationToken.None);

        _outbox.Verify(o => o.Enqueue(It.Is<FeedbackSubmittedEvent>(e => e.CommentExcerpt!.Length == 203), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Submit_for_unknown_or_inactive_store_is_rejected()
    {
        var inactive = Store.Create("STR-2", "Closed", "Pune");
        inactive.Deactivate();
        _stores.Setup(s => s.GetByIdAsync(inactive.Id, It.IsAny<CancellationToken>())).ReturnsAsync(inactive);
        var service = CreateService();

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.SubmitAsync(new SubmitFeedbackRequest(Guid.NewGuid(), 4, null, FeedbackChannel.InStore, null, null), CancellationToken.None));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.SubmitAsync(new SubmitFeedbackRequest(inactive.Id, 4, null, FeedbackChannel.InStore, null, null), CancellationToken.None));
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private FeedbackDto Dto(Guid customerId) =>
        new(Guid.NewGuid(), customerId, _store.Id, _store.Name, 4, null, FeedbackChannel.InStore, null, FeedbackCategory.Other,
            CategorySource.Automatic, Sentiment.Positive, 0.5m, DateTime.UtcNow, null);

    [Fact]
    public async Task Customer_can_read_own_feedback_but_not_others()
    {
        var own = Dto(_customerId);
        var other = Dto(Guid.NewGuid());
        _feedback.Setup(f => f.GetDtoByIdAsync(own.Id, It.IsAny<CancellationToken>())).ReturnsAsync(own);
        _feedback.Setup(f => f.GetDtoByIdAsync(other.Id, It.IsAny<CancellationToken>())).ReturnsAsync(other);
        var service = CreateService();

        Assert.Equal(own, await service.GetByIdAsync(own.Id, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(other.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Manager_can_read_any_feedback()
    {
        var other = Dto(Guid.NewGuid());
        _feedback.Setup(f => f.GetDtoByIdAsync(other.Id, It.IsAny<CancellationToken>())).ReturnsAsync(other);
        _currentUser.Setup(u => u.IsInRole(Roles.StoreManager)).Returns(true);

        Assert.Equal(other, await CreateService().GetByIdAsync(other.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Recategorize_enqueues_event_only_when_category_changes()
    {
        var feedback = CustomerFeedback.Submit(_customerId, _store.Id, 2, "x", FeedbackChannel.InStore, null, FeedbackCategory.Other, Sentiment.Negative, -0.5m, DateTime.UtcNow);
        _feedback.Setup(f => f.GetByIdAsync(feedback.Id, It.IsAny<CancellationToken>())).ReturnsAsync(feedback);
        _feedback.Setup(f => f.GetDtoByIdAsync(feedback.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Dto(_customerId));
        var service = CreateService();

        await service.RecategorizeAsync(feedback.Id, new RecategorizeFeedbackRequest(FeedbackCategory.Cleanliness), CancellationToken.None);
        await service.RecategorizeAsync(feedback.Id, new RecategorizeFeedbackRequest(FeedbackCategory.Cleanliness), CancellationToken.None);

        _outbox.Verify(o => o.Enqueue(
            It.Is<FeedbackRecategorizedEvent>(e => e.PreviousCategory == "Other" && e.NewCategory == "Cleanliness"),
            EventRoutingKeys.FeedbackRecategorized), Times.Once);
    }

    [Fact]
    public async Task Recategorize_unknown_feedback_throws() =>
        await Assert.ThrowsAsync<NotFoundException>(() =>
            CreateService().RecategorizeAsync(Guid.NewGuid(), new RecategorizeFeedbackRequest(FeedbackCategory.Pricing), CancellationToken.None));

    [Fact]
    public async Task GetMine_clamps_paging_to_current_customer()
    {
        await CreateService().GetMineAsync(0, 500, CancellationToken.None);

        _feedback.Verify(f => f.GetByCustomerAsync(_customerId, 1, 100, It.IsAny<CancellationToken>()), Times.Once);
    }
}

public class StoreServiceTests
{
    [Fact]
    public async Task Active_stores_are_cached()
    {
        var repository = new Mock<IStoreRepository>();
        repository.Setup(r => r.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new StoreDto(Guid.NewGuid(), "S1", "Store", "City")]);
        var service = new StoreService(repository.Object, TestCache.Create());

        await service.GetActiveStoresAsync(CancellationToken.None);
        var second = await service.GetActiveStoresAsync(CancellationToken.None);

        Assert.Single(second);
        repository.Verify(r => r.GetActiveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Lookups_contain_all_enum_values_with_friendly_labels()
    {
        var lookups = new StoreService(Mock.Of<IStoreRepository>(), TestCache.Create()).GetLookups();

        Assert.Equal(Enum.GetValues<FeedbackCategory>().Length, lookups.Categories.Count);
        Assert.Contains(lookups.Categories, c => c.Label == "Checkout / Wait Time");
        Assert.Contains(lookups.Channels, c => c.Label == "Mobile App");
        Assert.Equal(3, lookups.Sentiments.Count);
    }

    [Theory]
    [InlineData("ProductQuality", "Product Quality")]
    [InlineData("StaffBehaviour", "Staff Behaviour")]
    [InlineData("Other", "Other")]
    public void Humanize_splits_pascal_case(string value, string expected) => Assert.Equal(expected, StoreService.Humanize(value));

    [Fact]
    public async Task Category_rules_are_loaded_once_and_cached()
    {
        var repository = new Mock<ICategoryRuleRepository>();
        repository.Setup(r => r.GetActiveRulesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new KeywordRule(FeedbackCategory.Pricing, "price", 1)]);
        var provider = new CachedCategoryRuleProvider(repository.Object, TestCache.Create());

        await provider.GetRulesAsync(CancellationToken.None);
        var rules = await provider.GetRulesAsync(CancellationToken.None);

        Assert.Single(rules);
        repository.Verify(r => r.GetActiveRulesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
