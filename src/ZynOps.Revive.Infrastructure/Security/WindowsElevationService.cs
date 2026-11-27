using System.Security.Principal;
using ZynOps.Revive.Core.Interfaces;

namespace ZynOps.Revive.Infrastructure.Security;

public sealed class WindowsElevationService : IElevationService
{
    public bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
}
