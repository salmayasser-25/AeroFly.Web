using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AeroFly.Web.Migrations
{
    /// <inheritdoc />
    public partial class FixPointsTransactionRewardAccountRelationship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PointsTransactions_RewardAccounts_RewardAccountAccountId",
                table: "PointsTransactions");

            migrationBuilder.DropIndex(
                name: "IX_PointsTransactions_RewardAccountAccountId",
                table: "PointsTransactions");

            migrationBuilder.DropColumn(
                name: "RewardAccountAccountId",
                table: "PointsTransactions");

            migrationBuilder.CreateIndex(
                name: "IX_PointsTransactions_AccountId",
                table: "PointsTransactions",
                column: "AccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_PointsTransactions_RewardAccounts_AccountId",
                table: "PointsTransactions",
                column: "AccountId",
                principalTable: "RewardAccounts",
                principalColumn: "AccountId",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PointsTransactions_RewardAccounts_AccountId",
                table: "PointsTransactions");

            migrationBuilder.DropIndex(
                name: "IX_PointsTransactions_AccountId",
                table: "PointsTransactions");

            migrationBuilder.AddColumn<int>(
                name: "RewardAccountAccountId",
                table: "PointsTransactions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_PointsTransactions_RewardAccountAccountId",
                table: "PointsTransactions",
                column: "RewardAccountAccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_PointsTransactions_RewardAccounts_RewardAccountAccountId",
                table: "PointsTransactions",
                column: "RewardAccountAccountId",
                principalTable: "RewardAccounts",
                principalColumn: "AccountId",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
