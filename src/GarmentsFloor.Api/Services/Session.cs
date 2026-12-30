using System.Security.Claims;
using GarmentsFloor.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace GarmentsFloor.Api.Services;

/// <summary>The signed-in person, or the app itself when a background job is at work.</summary>
public sealed class HttpActor(IHttpContextAccessor http) : IActor
{
    public string Name => http.HttpContext?.User.Identity?.Name ?? "Garments Floor";
}

public static class Session
{
    private const string Stamp = "stamp";

    public static Task SignIn(HttpContext http, User user) => http.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(
        [new(ClaimTypes.Email, user.Email), new(ClaimTypes.Name, user.Name.En), new(ClaimTypes.Role, user.Role.ToString()), new(Stamp, user.Stamp.ToString())], CookieAuthenticationDefaults.AuthenticationScheme)));

    /// <summary>Asked on every request, so a blocked account or a new password ends open sessions at once.</summary>
    public static Task Validate(CookieValidatePrincipalContext context)
    {
        var store = context.HttpContext.RequestServices.GetRequiredService<FloorStore>();
        if (Current(context.Principal!, store) is { Active: true } user && context.Principal!.FindFirstValue(Stamp) == user.Stamp.ToString()) return Task.CompletedTask;
        context.RejectPrincipal();
        return context.HttpContext.SignOutAsync();
    }

    public static User? Current(ClaimsPrincipal who, FloorStore store) =>
        who.FindFirstValue(ClaimTypes.Email) is { } email ? store.Use(d => d.Users.Find(u => u.Email == email)) : null;

    public static Role RoleOf(this ClaimsPrincipal who) => Enum.Parse<Role>(who.FindFirstValue(ClaimTypes.Role)!);
}
