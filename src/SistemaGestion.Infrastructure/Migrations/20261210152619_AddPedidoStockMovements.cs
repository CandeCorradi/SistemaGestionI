using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaGestion.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPedidoStockMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PedidoId",
                table: "MovimientosStock",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_PedidoId",
                table: "MovimientosStock",
                column: "PedidoId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_PedidoId_ProductoId_Tipo",
                table: "MovimientosStock",
                columns: new[] { "PedidoId", "ProductoId", "Tipo" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MovimientosStock_Pedidos_PedidoId",
                table: "MovimientosStock",
                column: "PedidoId",
                principalTable: "Pedidos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MovimientosStock_Pedidos_PedidoId",
                table: "MovimientosStock");

            migrationBuilder.DropIndex(
                name: "IX_MovimientosStock_PedidoId",
                table: "MovimientosStock");

            migrationBuilder.DropIndex(
                name: "IX_MovimientosStock_PedidoId_ProductoId_Tipo",
                table: "MovimientosStock");

            migrationBuilder.DropColumn(
                name: "PedidoId",
                table: "MovimientosStock");
        }
    }
}
