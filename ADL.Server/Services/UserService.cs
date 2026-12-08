using ADL.Server.Authorization;
using AdlpLib.Persistence;
using AdlpLib.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ADL.Server.Services;

/// <summary>
/// Данные пользователя, доступные приложению.
/// Хеш пароля не передаётся наружу.
/// </summary>
public sealed record UserDto(
    uint Id,
    string Login,
    string FIO,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<string> Permissions);

/// <summary>
/// Сервис управления пользователями и их разрешениями.
/// </summary>
public sealed class UserService
{
    private const int MinPasswordLength = 8;

    private readonly IDbContextFactory<AdlpDbContext> _dbFactory;
    private readonly IPasswordHasher<UserEntity> _passwordHasher;

    public UserService(IDbContextFactory<AdlpDbContext> dbFactory,
        IPasswordHasher<UserEntity> passwordHasher)
    {
        _dbFactory = dbFactory;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// Создаёт первоначального администратора,
    /// если в базе ещё нет пользователей.
    /// Логин: Admin.
    /// Пароль: admin.
    /// </summary>
    public async Task<bool> EnsureInitialAdminAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db =
            await _dbFactory.CreateDbContextAsync(cancellationToken);

        // Если пользователи уже существуют, ничего не делаем.
        if(await db.Users.AnyAsync(cancellationToken))
            return false;

        var now = DateTime.UtcNow;

        var admin = new UserEntity
        {
            Login = "admin",
            FIO = "Администратор ADL",
            CreatedAt = now,
            UpdatedAt = now
        };

        // Хешируем первоначальный пароль.
        admin.PasswordHash = _passwordHasher.HashPassword(
            admin,
            "admin");

        // Назначаем все разрешения из каталога ADL.
        foreach(var permission in AdlPermissions.All)
        {
            admin.Permissions.Add(new UserPermissionEntity
            {
                User = admin,
                PermissionCode = permission.Code
            });
        }

        db.Users.Add(admin);

        await db.SaveChangesAsync(cancellationToken);

        return true;
    }

    /// <summary>
    /// Получение списка пользователей.
    /// </summary>
    public async Task<IReadOnlyList<UserDto>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db =
            await _dbFactory.CreateDbContextAsync(cancellationToken);

        var users = await db.Users
            .AsNoTracking()
            .Include(x => x.Permissions)
            .OrderBy(x => x.Login)
            .ToListAsync(cancellationToken);

        return users.Select(ToDto).ToList();
    }

    /// <summary>
    /// Получение пользователя по идентификатору.
    /// </summary>
    public async Task<UserDto?> GetByIdAsync(
        uint userId,
        CancellationToken cancellationToken = default)
    {
        await using var db =
            await _dbFactory.CreateDbContextAsync(cancellationToken);

        var user = await db.Users
            .AsNoTracking()
            .Include(x => x.Permissions)
            .FirstOrDefaultAsync(
                x => x.Id == userId,
                cancellationToken);

        return user == null ? null : ToDto(user);
    }

    /// <summary>
    /// Создание пользователя.
    /// Пароль перед сохранением преобразуется в хеш.
    /// </summary>
    /// <summary>
    /// Создание пользователя без разрешений.
    /// </summary>
    public Task<UserDto> CreateAsync(
        string login,
        string password,
        string fio,
        CancellationToken cancellationToken = default)
    {
        return CreateAsync(
            login,
            password,
            fio,
            Array.Empty<string>(),
            cancellationToken);
    }

    /// <summary>
    /// Создание пользователя вместе с назначением разрешений.
    /// Все изменения сохраняются одной операцией.
    /// </summary>
    public async Task<UserDto> CreateAsync(
        string login,
        string password,
        string fio,
        IEnumerable<string> permissionCodes,
        CancellationToken cancellationToken = default)
    {
        login = NormalizeLogin(login);
        fio = ValidateFio(fio);
        ValidatePassword(password);

        var codes = ValidatePermissionCodes(permissionCodes);

        await using var db =
            await _dbFactory.CreateDbContextAsync(cancellationToken);

        var exists = await db.Users
            .AnyAsync(x => x.Login == login, cancellationToken);

        if(exists)
            throw new InvalidOperationException(
                $"Пользователь с логином '{login}' уже существует.");

        var now = DateTime.UtcNow;

        var user = new UserEntity
        {
            Login = login,
            FIO = fio,
            CreatedAt = now,
            UpdatedAt = now
        };

        user.PasswordHash = _passwordHasher.HashPassword(
            user,
            password);

        // Добавляем разрешения непосредственно в новую сущность.
        foreach(var code in codes)
        {
            user.Permissions.Add(new UserPermissionEntity
            {
                User = user,
                PermissionCode = code
            });
        }

        db.Users.Add(user);

        // EF Core сохранит пользователя и разрешения транзакционно.
        await db.SaveChangesAsync(cancellationToken);

        return ToDto(user);
    }

    /// <summary>
    /// Изменение логина и ФИО пользователя.
    /// </summary>
    /// <summary>
    /// Изменение логина и ФИО пользователя.
    /// Совместимость с прежним интерфейсом сервиса.
    /// </summary>
    public Task<bool> UpdateAsync(
        uint userId,
        string login,
        string fio,
        CancellationToken cancellationToken = default)
    {
        return UpdateAsync(
            userId,
            login,
            fio,
            null,
            null,
            cancellationToken);
    }

    /// <summary>
    /// Комплексное изменение пользователя:
    /// логин, ФИО, разрешения и пароль.
    /// Все изменения сохраняются одной операцией.
    /// null означает, что соответствующее поле не изменяется.
    /// Пустой список разрешений означает удаление всех разрешений.
    /// </summary>
    public async Task<bool> UpdateAsync(
        uint userId,
        string? login,
        string? fio,
        IEnumerable<string>? permissionCodes,
        string? newPassword,
        CancellationToken cancellationToken = default)
    {
        if(login != null)
            login = NormalizeLogin(login);

        if(fio != null)
            fio = ValidateFio(fio);

        var codes = permissionCodes == null
            ? null
            : ValidatePermissionCodes(permissionCodes);

        var changePassword = !string.IsNullOrWhiteSpace(newPassword);

        if(login == null &&
            fio == null &&
            codes == null &&
            !changePassword)
        {
            throw new ArgumentException(
                "Не указаны изменения пользователя.");
        }

        if(changePassword)
            ValidatePassword(newPassword!);

        await using var db =
            await _dbFactory.CreateDbContextAsync(cancellationToken);

        var user = await db.Users
            .Include(x => x.Permissions)
            .FirstOrDefaultAsync(
                x => x.Id == userId,
                cancellationToken);

        if(user == null)
            return false;

        // Изменение логина.
        if(login != null)
        {
            var loginExists = await db.Users.AnyAsync(
                x => x.Id != userId && x.Login == login,
                cancellationToken);

            if(loginExists)
                throw new InvalidOperationException(
                    $"Логин '{login}' уже используется.");

            user.Login = login;
        }

        // Изменение ФИО.
        if(fio != null)
            user.FIO = fio;

        // Замена разрешений.
        if(codes != null)
        {
            var selectedCodes = codes.ToHashSet(StringComparer.Ordinal);

            // Удаляем права, которые больше не назначены.
            var permissionsToRemove = user.Permissions
                .Where(x => !selectedCodes.Contains(x.PermissionCode))
                .ToList();

            foreach(var permission in permissionsToRemove)
            {
                user.Permissions.Remove(permission);
                db.UserPermissions.Remove(permission);
            }

            // Добавляем только новые права.
            foreach(var code in selectedCodes)
            {
                var alreadyExists = user.Permissions.Any(
                    x => x.PermissionCode == code);

                if(!alreadyExists)
                {
                    user.Permissions.Add(new UserPermissionEntity
                    {
                        User = user,
                        UserId = user.Id,
                        PermissionCode = code
                    });
                }
            }
        }

        // Изменение пароля.
        if(changePassword)
        {
            user.PasswordHash = _passwordHasher.HashPassword(
                user,
                newPassword!);
        }

        user.UpdatedAt = DateTime.UtcNow;

        // Все изменения сохраняются вместе.
        await db.SaveChangesAsync(cancellationToken);

        return true;
    }

    /// <summary>
    /// Проверка и нормализация списка разрешений.
    /// </summary>
    private static string[] ValidatePermissionCodes(
        IEnumerable<string> permissionCodes)
    {
        ArgumentNullException.ThrowIfNull(permissionCodes);

        var codes = permissionCodes
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if(codes.Any(x => x.Length > 150 || x.Any(char.IsWhiteSpace)))
            throw new ArgumentException(
                "Некорректный код разрешения.",
                nameof(permissionCodes));

        var unknownPermissions = codes
            .Where(x => !AdlPermissions.Contains(x))
            .ToArray();

        if(unknownPermissions.Length > 0)
        {
            throw new ArgumentException(
                $"Неизвестные разрешения: {string.Join(", ", unknownPermissions)}");
        }

        return codes;
    }

    /// <summary>
    /// Проверка логина и пароля.
    /// Возвращает данные пользователя при успешной проверке.
    /// </summary>
    public async Task<UserDto?> AuthenticateAsync(
        string login,
        string password,
        CancellationToken cancellationToken = default)
    {
        if(string.IsNullOrWhiteSpace(login) ||
            string.IsNullOrEmpty(password))
            return null;

        login = login.Trim().ToLowerInvariant();

        await using var db =
            await _dbFactory.CreateDbContextAsync(cancellationToken);

        var user = await db.Users
            .Include(x => x.Permissions)
            .FirstOrDefaultAsync(
                x => x.Login == login,
                cancellationToken);

        if(user == null)
            return null;

        var result = _passwordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            password);

        if(result == PasswordVerificationResult.Failed)
            return null;

        // При необходимости обновляем устаревший формат хеша.
        if(result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.HashPassword(
                user,
                password);

            user.UpdatedAt = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);
        }

        return ToDto(user);
    }

    /// <summary>
    /// Изменение собственного пароля с проверкой старого.
    /// </summary>
    public async Task<bool> ChangePasswordAsync(
        uint userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        ValidatePassword(newPassword);

        await using var db =
            await _dbFactory.CreateDbContextAsync(cancellationToken);

        var user = await db.Users.FirstOrDefaultAsync(
            x => x.Id == userId,
            cancellationToken);

        if(user == null)
            return false;

        var result = _passwordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            currentPassword);

        if(result == PasswordVerificationResult.Failed)
            return false;

        user.PasswordHash = _passwordHasher.HashPassword(
            user,
            newPassword);

        user.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken);

        return true;
    }

    /// <summary>
    /// Административный сброс пароля пользователя.
    /// </summary>
    public Task<bool> ResetPasswordAsync(
        uint userId,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        return UpdateAsync(
            userId,
            null,
            null,
            null,
            newPassword,
            cancellationToken);
    }

    /// <summary>
    /// Замена разрешений пользователя.
    /// </summary>
    public Task<bool> SetPermissionsAsync(
        uint userId,
        IEnumerable<string> permissionCodes,
        CancellationToken cancellationToken = default)
    {
        return UpdateAsync(
            userId,
            null,
            null,
            permissionCodes,
            null,
            cancellationToken);
    }

    /// <summary>
    /// Проверка наличия конкретного разрешения.
    /// </summary>
    public async Task<bool> HasPermissionAsync(
        uint userId,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        if(string.IsNullOrWhiteSpace(permissionCode))
            return false;

        await using var db =
            await _dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.UserPermissions.AnyAsync(
            x => x.UserId == userId &&
                 x.PermissionCode == permissionCode,
            cancellationToken);
    }

    /// <summary>
    /// Удаление пользователя.
    /// Его разрешения удаляются каскадно.
    /// </summary>
    public async Task<bool> DeleteAsync(
        uint userId,
        CancellationToken cancellationToken = default)
    {
        await using var db =
            await _dbFactory.CreateDbContextAsync(cancellationToken);

        var user = await db.Users.FirstOrDefaultAsync(
            x => x.Id == userId,
            cancellationToken);

        if(user == null)
            return false;

        db.Users.Remove(user);

        await db.SaveChangesAsync(cancellationToken);

        return true;
    }

    /// <summary>
    /// Преобразование сущности в DTO без передачи хеша пароля.
    /// </summary>
    private static UserDto ToDto(UserEntity user)
    {
        return new UserDto(
            user.Id,
            user.Login,
            user.FIO,
            user.CreatedAt,
            user.UpdatedAt,
            user.Permissions
                .Select(x => x.PermissionCode)
                .OrderBy(x => x)
                .ToList());
    }

    /// <summary>
    /// Нормализация и проверка логина.
    /// </summary>
    private static string NormalizeLogin(string login)
    {
        if(string.IsNullOrWhiteSpace(login))
            throw new ArgumentException("Логин не указан.");

        login = login.Trim().ToLowerInvariant();

        if(login.Length > 100 || login.Any(char.IsWhiteSpace))
            throw new ArgumentException("Некорректный логин.");

        return login;
    }

    /// <summary>
    /// Проверка ФИО.
    /// </summary>
    private static string ValidateFio(string fio)
    {
        if(string.IsNullOrWhiteSpace(fio))
            throw new ArgumentException("ФИО не указано.");

        fio = fio.Trim();

        if(fio.Length > 255)
            throw new ArgumentException("ФИО слишком длинное.");

        return fio;
    }

    /// <summary>
    /// Проверка пароля.
    /// </summary>
    private static void ValidatePassword(string password)
    {
        if(string.IsNullOrWhiteSpace(password) ||
            password.Length < MinPasswordLength)
        {
            throw new ArgumentException(
                $"Пароль должен содержать минимум {MinPasswordLength} символов.");
        }
    }
}