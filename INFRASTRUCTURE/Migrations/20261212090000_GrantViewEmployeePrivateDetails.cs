using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <summary>
    /// Bank, SSNIT and Ghana Card numbers, birth date, address, marital status, religion and family now need
    /// <c>CanViewEmployeePrivateDetails</c>. Roles that edit employee records already maintain these fields, so they get the
    /// key with the same access types. Every other role loses sight of them until an administrator assigns the key.
    /// Data only; the model is unchanged.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261212090000_GrantViewEmployeePrivateDetails")]
    public partial class GrantViewEmployeePrivateDetails : Migration
    {
        public const string Key = "CanViewEmployeePrivateDetails";
        public const string From = "CanUpdateEmployeeInfo";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql(GrantProductSectionPermissions.Grant(Key, From));

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql($$"""
                DELETE FROM "PermissionTypes" WHERE "Key" = '{{Key}}';
                DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{{Key}}';
                """);
    }
}
