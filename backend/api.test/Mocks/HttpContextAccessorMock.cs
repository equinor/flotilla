using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Api.Test.Mocks
{
    public class MockHttpContextAccessor : IHttpContextAccessor
    {
        private readonly HttpContextAccessor requestHttpContextAccessor = new();

        public List<string> Roles { get; private set; } = ["Role.Admin"];

        private HttpContext GetHttpContextWithRoles()
        {
            var context = new DefaultHttpContext();
            context.Request.RouteValues = new RouteValueDictionary(
                requestHttpContextAccessor.HttpContext?.Request.RouteValues
            );

            var claims = Roles.Select(r => new Claim(ClaimTypes.Role, r)).ToList();
            var identity = new ClaimsIdentity(claims, "mock");
            var principal = new ClaimsPrincipal(identity);

            context.User = principal;

            return context;
        }

        public void SetHttpContextRoles(List<string> roles)
        {
            Roles = roles;
        }

        public HttpContext? HttpContext
        {
            get => GetHttpContextWithRoles();
            set => requestHttpContextAccessor.HttpContext = value;
        }
    }
}
