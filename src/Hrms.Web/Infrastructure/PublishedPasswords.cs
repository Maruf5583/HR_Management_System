using System.Security.Cryptography;
using System.Text;
using Hrms.Identity.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace Hrms.Web.Infrastructure;

/// <summary>
/// The demo passwords this repository once shipped with. They are public, so they can never be set
/// again, and outside Development they cannot sign in. Only their SHA-256 hashes are kept here.
/// </summary>
public class PublishedPasswords : IPasswordValidator<ApplicationUser>
{
    private static readonly HashSet<string> Hashes = new(StringComparer.Ordinal)
    {
        "AD89B64D66CAA8E30E5D5CE4A9763F4ECC205814C412175F3E2C50027471426D",
        "3642C2859DC04647363138E68ADD59F2F467ACE6F4EC56229F904A31AFF3DADE",
        "D333B937E8BD5D8DE311DC95DDEE78F1B33EB7A39F966A1ABA4DF902D3FE3626"
    };

    public static bool Contains(string password)
        => Hashes.Contains(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password))));

    public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password)
        => Task.FromResult(password != null && Contains(password)
            ? IdentityResult.Failed(new IdentityError
            {
                Code = "PublishedPassword",
                Description = "This password was published and is not safe. Choose another one."
            })
            : IdentityResult.Success);
}
