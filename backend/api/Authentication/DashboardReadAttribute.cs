using Api.Controllers.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace Api.Authentication
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class DashboardReadAttribute : AuthorizeAttribute
    {
        public DashboardReadAttribute()
        {
            AuthenticationSchemes =
                JwtBearerDefaults.AuthenticationScheme
                + ","
                + DashboardDeviceAuthenticationHandler.SchemeName;
            Policy = Role.Any;
        }
    }
}
