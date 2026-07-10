using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VideoPipeline.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDownloadFieldsToVideoRecord : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "FileSizeBytes",
                table: "Videos",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDownloaded",
                table: "Videos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LocalFilePath",
                table: "Videos",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FileSizeBytes",
                table: "Videos");

            migrationBuilder.DropColumn(
                name: "IsDownloaded",
                table: "Videos");

            migrationBuilder.DropColumn(
                name: "LocalFilePath",
                table: "Videos");
        }
    }
}
