
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using VivuqeQRSystem.Data;
using VivuqeQRSystem.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography;
using System.Text;

using VivuqeQRSystem.Services;
using VivuqeQRSystem.Authorization;

namespace VivuqeQRSystem.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IAuditService _auditService;
        private readonly IPasswordHasher<User> _passwordHasher;

        public AccountController(ApplicationDbContext context, IAuditService auditService, IPasswordHasher<User> passwordHasher)
        {
            _context = context;
            _auditService = auditService;
            _passwordHasher = passwordHasher;
        }

        [HttpGet]
        public IActionResult Login()
        {
            return View();
        }

        [HttpGet]
        public IActionResult AccessDenied()
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string username, string password, string? returnUrl = null)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Username and Password are required.";
                return View();
            }

            var user = await _context.Users.SingleOrDefaultAsync(u => u.Username == username);
            
            if (user == null)
            {
                ViewBag.Error = "Invalid credentials";
                return View();
            }

            if (!user.IsActive)
            {
                ViewBag.Error = "This account is disabled. Contact the administrator.";
                return View();
            }

            var storedValueIsIdentityHash = IsIdentityPasswordHash(user.Password);
            var verification = storedValueIsIdentityHash
                ? _passwordHasher.VerifyHashedPassword(user, user.Password, password)
                : PasswordVerificationResult.Failed;

            // Temporary compatibility path for rows created by the old plaintext-password system.
            // Remove this branch after every legacy user has logged in once or reset their password.
            if (!storedValueIsIdentityHash
                && IsKnownLegacyPlainTextValue(user.Password)
                && FixedTimeEquals(user.Password, password))
            {
                user.Password = _passwordHasher.HashPassword(user, password);
                await _context.SaveChangesAsync();
                verification = PasswordVerificationResult.Success;
            }

            if (verification == PasswordVerificationResult.Failed)
            {
                ViewBag.Error = "Invalid credentials";
                return View();
            }

            if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.Password = _passwordHasher.HashPassword(user, password);
                await _context.SaveChangesAsync();
            }

            // Create claims
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Role, user.Role),
                new Claim("FullName", string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName)
            };
            claims.AddRange(AppPermissions.CreateClaims(user));

            var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var authProperties = new AuthenticationProperties
            {
                IsPersistent = true
            };

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(claimsIdentity),
                authProperties);

            await _auditService.LogAsync("Login", "User", user.Id.ToString(), $"User '{user.Username}' logged in successfully");

            if (user.Role == "FoodTruck")
                return RedirectToAction("Workstation", "FoodTruck");

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            // Redirect Seniors to their assigned event
            if (user.Role == "Senior" && user.AssignedEventId.HasValue)
            {
                return RedirectToAction("Details", "Events", new { id = user.AssignedEventId });
            }

            return RedirectToAction("Index", "Home");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var username = User.Identity?.Name ?? "Unknown";
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            await _auditService.LogAsync("Logout", "User", username, $"User '{username}' logged out");
            return RedirectToAction("Login");
        }

        private static bool IsIdentityPasswordHash(string storedValue)
        {
            if (string.IsNullOrWhiteSpace(storedValue)) return false;
            try
            {
                var bytes = Convert.FromBase64String(storedValue);
                return bytes.Length > 0 && (bytes[0] == 0x00 || bytes[0] == 0x01);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private static bool IsKnownLegacyPlainTextValue(string storedValue)
        {
            return !string.IsNullOrEmpty(storedValue)
                && storedValue.Length <= 256
                && storedValue.All(c => !char.IsControl(c));
        }

        private static bool FixedTimeEquals(string left, string right)
        {
            var leftBytes = Encoding.UTF8.GetBytes(left);
            var rightBytes = Encoding.UTF8.GetBytes(right);
            return leftBytes.Length == rightBytes.Length
                && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
        }
    }
}
