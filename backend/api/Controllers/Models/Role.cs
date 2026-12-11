namespace Api.Controllers.Models
{
    /// <summary>
    /// Authorization policy names. Non-admin roles are always tied to an installation
    /// (<c>Role.User.CODE</c> or <c>Role.ReadOnly.CODE</c>). The policies check the
    /// <c>{installationCode}</c> route value, and the services filter data by the user's installations.
    /// </summary>
    public static class Role
    {
        /// <summary>
        /// The user must be an admin
        /// </summary>
        public const string Admin = "Admin";

        /// <summary>
        /// The user must be an admin or have a <c>Role.User.CODE</c> role, where CODE is the
        /// <c>{installationCode}</c> route value when the route has one
        /// </summary>
        public const string User = "User";

        /// <summary>
        /// The user must be an admin or have a <c>Role.User.CODE</c> or <c>Role.ReadOnly.CODE</c> role,
        /// where CODE is the <c>{installationCode}</c> route value when the route has one
        /// </summary>
        public const string Any = "Any";
    }
}
