using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkillPledgeVFBJ1.Data.Migrations
{
    /// <inheritdoc />
    public partial class DisableLegacyDemoCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE [AspNetUsers]
                SET [PasswordHash] = NULL,
                    [EmailConfirmed] = 0,
                    [SecurityStamp] = CONVERT(nvarchar(36), NEWID())
                WHERE [Email] IN (
                    N'maja.kovac@workpulse.test',
                    N'luka.babic@workpulse.test',
                    N'ana.horvat@workpulse.test',
                    N'ivan.maric@workpulse.test',
                    N'petra.novak@workpulse.test'
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
