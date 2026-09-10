using System.Security.Claims;
using VivuqeQRSystem.Models;

namespace VivuqeQRSystem.Authorization;

public static class AppPermissions
{
    public const string ClaimType = "StageUpPermission";
    public const string FinanceAdd = "Finance.Add";
    public const string FinanceView = "Finance.View";
    public const string FinanceManage = "Finance.Manage";

    public const string FinanceAddPolicy = "FinanceAdd";
    public const string FinanceViewPolicy = "FinanceView";
    public const string FinanceManagePolicy = "FinanceManage";

    public static IEnumerable<Claim> CreateClaims(User user)
    {
        if (user.CanAddFinance)
            yield return new Claim(ClaimType, FinanceAdd);
        if (user.CanViewFinance)
            yield return new Claim(ClaimType, FinanceView);
        if (user.CanManageFinance)
            yield return new Claim(ClaimType, FinanceManage);
    }

    public static bool Has(ClaimsPrincipal user, string permission)
    {
        return user.IsInRole("Admin") || user.HasClaim(ClaimType, permission);
    }
}
