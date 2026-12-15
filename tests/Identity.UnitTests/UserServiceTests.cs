using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Common.Pagination;
using BuildingBlocks.Common.Security;
using Identity.Application.Abstractions;
using Identity.Application.Services;
using Identity.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using TestSupport;

namespace Identity.UnitTests;

public class UserServiceTests
{
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IRefreshTokenRepository> _tokens = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private UserService CreateService() =>
        new(_users.Object, _tokens.Object, _unitOfWork.Object, new FakeTimeProvider(new DateTimeOffset(TestData.Now)), NullLogger<UserService>.Instance);

    private User Existing()
    {
        var user = TestData.Customer();
        _users.Setup(u => u.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        return user;
    }

    [Fact]
    public async Task GetById_returns_dto()
    {
        var user = Existing();

        var dto = await CreateService().GetByIdAsync(user.Id, CancellationToken.None);

        Assert.Equal(user.Email, dto.Email);
        Assert.Equal(Roles.Customer, dto.Role);
    }

    [Fact]
    public async Task GetById_unknown_user_throws_not_found() =>
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().GetByIdAsync(Guid.NewGuid(), CancellationToken.None));

    [Fact]
    public async Task GetUsers_clamps_paging_and_maps_items()
    {
        _users.Setup(u => u.GetPagedAsync(1, 100, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<User>([TestData.Customer()], 1, 100, 1));

        var result = await CreateService().GetUsersAsync(0, 1000, null, CancellationToken.None);

        Assert.Single(result.Items);
        Assert.Equal(100, result.PageSize);
    }

    [Fact]
    public async Task GetUsers_rejects_unknown_role() =>
        await Assert.ThrowsAsync<RequestValidationException>(() => CreateService().GetUsersAsync(1, 10, "Hacker", CancellationToken.None));

    [Fact]
    public async Task ChangeRole_updates_role_and_revokes_sessions()
    {
        var user = Existing();
        var session = RefreshToken.Issue(user.Id, "h", TestData.Now, TimeSpan.FromDays(1));
        _tokens.Setup(t => t.GetActiveForUserAsync(user.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync([session]);

        var dto = await CreateService().ChangeRoleAsync(user.Id, Roles.StoreManager, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(Roles.StoreManager, dto.Role);
        Assert.True(session.IsRevoked);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Admin_cannot_change_own_role()
    {
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<ConflictException>(() => CreateService().ChangeRoleAsync(id, Roles.Customer, id, CancellationToken.None));
    }

    [Fact]
    public async Task ChangeRole_unknown_user_throws_not_found() =>
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().ChangeRoleAsync(Guid.NewGuid(), Roles.Admin, Guid.NewGuid(), CancellationToken.None));

    [Fact]
    public async Task Deactivate_revokes_sessions_and_activate_restores()
    {
        var user = Existing();
        var session = RefreshToken.Issue(user.Id, "h", TestData.Now, TimeSpan.FromDays(1));
        _tokens.Setup(t => t.GetActiveForUserAsync(user.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync([session]);
        var service = CreateService();

        var deactivated = await service.SetActiveAsync(user.Id, false, Guid.NewGuid(), CancellationToken.None);
        Assert.False(deactivated.IsActive);
        Assert.True(session.IsRevoked);

        var activated = await service.SetActiveAsync(user.Id, true, Guid.NewGuid(), CancellationToken.None);
        Assert.True(activated.IsActive);
    }

    [Fact]
    public async Task Admin_cannot_deactivate_self()
    {
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<ConflictException>(() => CreateService().SetActiveAsync(id, false, id, CancellationToken.None));
    }
}
