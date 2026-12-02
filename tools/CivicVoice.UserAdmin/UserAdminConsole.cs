using Microsoft.Extensions.Logging;

namespace CivicVoice.UserAdmin;

public sealed class UserAdminConsole(UserAdminService service, ILogger<UserAdminConsole> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            PrintMenu();
            Console.Write("Select an option: ");
            var selection = Console.ReadLine()?.Trim();
            if (selection == "9")
            {
                return;
            }

            var operation = selection switch
            {
                "1" => "ListUsers",
                "2" => "CreateCommissioner",
                "3" => "CreateOfficer",
                "4" => "AssignOfficerDepartment",
                "5" => "ResetPassword",
                "6" => "SetAccountStatus",
                "7" => "ViewUserDetails",
                "8" => "UnlockUser",
                _ => "InvalidSelection"
            };

            try
            {
                switch (selection)
                {
                    case "1":
                        await ListUsersAsync(cancellationToken);
                        break;
                    case "2":
                        await CreateUserAsync(commissioner: true, cancellationToken);
                        break;
                    case "3":
                        await CreateUserAsync(commissioner: false, cancellationToken);
                        break;
                    case "4":
                        await AssignOfficerAsync(cancellationToken);
                        break;
                    case "5":
                        await ResetPasswordAsync(cancellationToken);
                        break;
                    case "6":
                        await SetAccountStatusAsync(cancellationToken);
                        break;
                    case "7":
                        await ViewUserDetailsAsync(cancellationToken);
                        break;
                    case "8":
                        await UnlockUserAsync(cancellationToken);
                        break;
                    default:
                        Console.WriteLine("Choose a menu option from 1 through 9.");
                        break;
                }
            }
            catch (UserAdminException exception)
            {
                Console.WriteLine($"No change completed: {exception.Message}");
            }
            catch (Exception exception)
            {
                logger.LogError(
                    "Administrative operation {Operation} failed with {ExceptionType}.",
                    operation,
                    exception.GetType().Name);
                Console.WriteLine(
                    "The operation failed or its outcome could not be confirmed. Verify the account or assignment before retrying; diagnostic details are omitted to protect production connection information.");
            }

            Console.WriteLine();
        }
    }

    private async Task ListUsersAsync(CancellationToken cancellationToken)
    {
        var users = await service.ListUsersAsync(cancellationToken);
        Console.WriteLine();
        Console.WriteLine("{0,-36}  {1,-32}  {2,-28}  {3}", "ID", "EMAIL", "ROLE", "STATUS");
        foreach (var user in users)
        {
            Console.WriteLine("{0,-36}  {1,-32}  {2,-28}  {3}", user.Id, user.Email, user.Roles, user.Status);
        }
    }

    private async Task CreateUserAsync(bool commissioner, CancellationToken cancellationToken)
    {
        Console.Write("Email: ");
        var email = Console.ReadLine()?.Trim() ?? string.Empty;
        var password = ReadPassword("Password: ");
        var confirmation = ReadPassword("Confirm password: ");
        var roleName = commissioner ? "Commissioner" : "Officer";
        var confirmed = ConfirmWrite($"Create {roleName} account");
        if (commissioner)
        {
            await service.CreateCommissionerAsync(email, password, confirmation, confirmed, cancellationToken);
        }
        else
        {
            await service.CreateOfficerAsync(email, password, confirmation, confirmed, cancellationToken);
        }

        Console.WriteLine($"{roleName} account created.");
    }

    private async Task AssignOfficerAsync(CancellationToken cancellationToken)
    {
        var users = await service.ListUsersAsync(cancellationToken);
        foreach (var user in users)
        {
            Console.WriteLine($"{user.Id}  {user.Email}  {user.Roles}  {user.Status}");
        }

        Console.Write("Officer user ID: ");
        var userId = Console.ReadLine()?.Trim() ?? string.Empty;
        var departments = await service.GetActiveDepartmentsAsync(cancellationToken);
        if (departments.Count == 0)
        {
            Console.WriteLine("No active departments are available.");
            return;
        }

        foreach (var department in departments)
        {
            Console.WriteLine($"{department.Id}  {department.Name}");
        }

        Console.Write("Department ID: ");
        if (!int.TryParse(Console.ReadLine(), out var departmentId) || departmentId <= 0)
        {
            Console.WriteLine("Enter a valid positive department ID.");
            return;
        }

        var confirmed = ConfirmWrite("Assign this Officer to the selected department");
        await service.AssignOfficerToDepartmentAsync(userId, departmentId, confirmed, cancellationToken);
        Console.WriteLine("Officer department assignment completed.");
    }

    private async Task ResetPasswordAsync(CancellationToken cancellationToken)
    {
        Console.Write("User ID: ");
        var userId = Console.ReadLine()?.Trim() ?? string.Empty;
        var password = ReadPassword("New password: ");
        var confirmation = ReadPassword("Confirm new password: ");
        var confirmed = ConfirmWrite("Reset this user's password");
        await service.ResetPasswordAsync(userId, password, confirmation, confirmed, cancellationToken);
        Console.WriteLine("Password reset completed.");
    }

    private async Task SetAccountStatusAsync(CancellationToken cancellationToken)
    {
        Console.Write("User ID: ");
        var userId = Console.ReadLine()?.Trim() ?? string.Empty;
        Console.Write("Activate or deactivate? (A/D): ");
        var choice = Console.ReadLine()?.Trim();
        if (!string.Equals(choice, "A", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(choice, "D", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("Choose A to activate or D to deactivate.");
            return;
        }

        var active = string.Equals(choice, "A", StringComparison.OrdinalIgnoreCase);
        var confirmed = ConfirmWrite(active ? "Activate this account" : "Deactivate this account");
        await service.SetAccountActiveAsync(userId, active, confirmed, cancellationToken);
        Console.WriteLine(active ? "Account activated." : "Account deactivated.");
    }

    private async Task ViewUserDetailsAsync(CancellationToken cancellationToken)
    {
        Console.Write("User ID: ");
        var userId = Console.ReadLine()?.Trim() ?? string.Empty;
        var details = await service.GetUserDetailsAsync(userId, cancellationToken);
        if (details is null)
        {
            Console.WriteLine("User not found.");
            return;
        }

        Console.WriteLine($"Email: {details.Email}");
        Console.WriteLine($"ID: {details.Id}");
        Console.WriteLine($"Roles: {string.Join(", ", details.Roles)}");
        Console.WriteLine($"Status: {details.Status}");
        Console.WriteLine($"Email confirmed: {details.EmailConfirmed}");
        Console.WriteLine($"Phone: {details.PhoneNumber ?? "(not set)"}");
    }

    private async Task UnlockUserAsync(CancellationToken cancellationToken)
    {
        Console.Write("User ID: ");
        var userId = Console.ReadLine()?.Trim() ?? string.Empty;
        var confirmed = ConfirmWrite("Unlock this account");
        await service.UnlockUserAsync(userId, confirmed, cancellationToken);
        Console.WriteLine("Account unlocked.");
    }

    private static bool ConfirmWrite(string action)
    {
        Console.Write($"{action} in production? Type CONFIRM: ");
        return string.Equals(Console.ReadLine()?.Trim(), "CONFIRM", StringComparison.Ordinal);
    }

    private static string ReadPassword(string prompt)
    {
        Console.Write(prompt);
        var password = new System.Text.StringBuilder();
        try
        {
            while (true)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    return password.ToString();
                }

                if (key.Key == ConsoleKey.Backspace)
                {
                    if (password.Length > 0)
                    {
                        password.Length--;
                    }

                    continue;
                }

                if (!char.IsControl(key.KeyChar))
                {
                    password.Append(key.KeyChar);
                }
            }
        }
        finally
        {
            password.Clear();
        }
    }

    private static void PrintMenu()
    {
        Console.WriteLine("CivicVoice Production User Management");
        Console.WriteLine("1. List all users");
        Console.WriteLine("2. Create Commissioner account");
        Console.WriteLine("3. Create Officer account");
        Console.WriteLine("4. Assign Officer to department");
        Console.WriteLine("5. Reset user password");
        Console.WriteLine("6. Activate or deactivate user");
        Console.WriteLine("7. View user details and assigned roles");
        Console.WriteLine("8. Unlock user account");
        Console.WriteLine("9. Exit");
    }
}
