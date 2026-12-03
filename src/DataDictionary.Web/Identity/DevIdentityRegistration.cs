namespace DataDictionary.Web.Identity;

/// <summary>
/// Entry points for the dev identity. In a Release build both methods do nothing and the sign-in code
/// (<c>DevIdentityEndpoints</c>) is not compiled at all.
/// </summary>
public static class DevIdentityRegistration
{
    /// <returns>True when the dev identity authentication scheme was registered.</returns>
    public static bool AddIfEnabled(IServiceCollection services, DevIdentityOptions options)
    {
#if DEBUG
        if (!options.Enabled)
        {
            return false;
        }

        DevIdentityEndpoints.AddAuthentication(services);
        return true;
#else
        return false;
#endif
    }

    public static void MapIfEnabled(WebApplication app, DevIdentityOptions options)
    {
#if DEBUG
        if (options.Enabled)
        {
            DevIdentityEndpoints.Map(app, options);
        }
#endif
    }
}
