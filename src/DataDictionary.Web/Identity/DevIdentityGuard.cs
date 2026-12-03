namespace DataDictionary.Web.Identity;

public static class DevIdentityGuard
{
#if DEBUG
    public const bool IsDebugBuild = true;
#else
    public const bool IsDebugBuild = false;
#endif

    /// <summary>
    /// Refuses to start (IT-SEC-04) when the dev identity is switched on in a Release build or outside Development.
    /// </summary>
    public static void EnsureAllowed(bool enabled, bool isDevelopmentEnvironment, bool isDebugBuild)
    {
        if (enabled && !(isDebugBuild && isDevelopmentEnvironment))
        {
            throw new InvalidOperationException(
                "The dev identity is enabled, but it is only allowed in a Debug build in the Development environment (R-SEC-04). "
                + "Remove the DevIdentity configuration.");
        }
    }
}
