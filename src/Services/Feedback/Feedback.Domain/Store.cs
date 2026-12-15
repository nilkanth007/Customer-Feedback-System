using BuildingBlocks.Domain;

namespace Feedback.Domain;

public sealed class Store : Entity
{
    private Store()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    public bool IsActive { get; private set; } = true;

    public static Store Create(string code, string name, string city, Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("Store code and name are required.");
        }

        return new Store
        {
            Id = id ?? Guid.NewGuid(),
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            City = city.Trim(),
        };
    }

    public void Deactivate() => IsActive = false;
}
