using Identity.Application.Contracts;
using Identity.Domain;

namespace Identity.Application.Services;

internal static class UserMappings
{
    public static UserDto ToDto(this User user) =>
        new(user.Id, user.FullName, user.Email, user.Role, user.IsActive, user.CreatedAtUtc, user.LastLoginAtUtc);
}
