using SharePlate.Application.Abstractions;
using SharePlate.Application.Common;
using SharePlate.Application.Contracts;
using SharePlate.Application.Matching;
using SharePlate.Domain;
using SharePlate.Domain.Entities;

namespace SharePlate.Application.Services;

/// <summary>Sign-up and login. Issues a JWT that carries the user's role.</summary>
public sealed class AuthService(
    IUserRepository users,
    IOrganizationRepository organizations,
    IPasswordHasher hasher,
    ITokenService tokens,
    KnowledgeService knowledge,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public async Task<AuthResponse> RegisterAsync(RegisterRequest r, CancellationToken ct = default)
    {
        if (r.Role == Role.Admin) throw new ForbiddenException("Admin accounts cannot be self-registered.");
        if (string.IsNullOrWhiteSpace(r.Password) || r.Password.Length < 8)
            throw new AppValidationException("Password must be at least 8 characters.");
        if (await users.EmailExistsAsync(r.Email.Trim().ToLowerInvariant(), ct))
            throw new ConflictException("An account with this email already exists.");

        var user = AppUser.Create(r.FullName, r.Email, r.Role, r.City, r.Latitude, r.Longitude, r.Phone, clock.UtcNow);
        user.SetPasswordHash(hasher.Hash(r.Password));
        await users.AddAsync(user, ct);

        if (r.Role == Role.Ngo)
        {
            var org = Organization.Create(user.Id,
                r.OrganizationName ?? r.FullName, r.City, r.Latitude, r.Longitude,
                r.CapacityKgPerDay ?? 0, r.AcceptedFoodTypes ?? [],
                r.PickupStartHour ?? 9, r.PickupEndHour ?? 21, r.OrganizationDescription);
            await organizations.AddAsync(org, ct);
            await knowledge.IndexOrganizationAsync(org, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);
        return Issue(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest r, CancellationToken ct = default)
    {
        var user = await users.GetByEmailAsync(r.Email.Trim().ToLowerInvariant(), ct);
        if (user is null || !hasher.Verify(user.PasswordHash, r.Password))
            throw new AppValidationException("Invalid email or password.");
        return Issue(user);
    }

    private AuthResponse Issue(AppUser user)
    {
        var (token, expires) = tokens.CreateToken(user);
        return new AuthResponse(token, expires, user.Id, user.FullName, user.Email, user.Role);
    }
}
