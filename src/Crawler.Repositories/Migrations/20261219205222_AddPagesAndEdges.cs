using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crawler.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AddPagesAndEdges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PagesCrawled",
                table: "CrawlJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "StartingDomain",
                table: "CrawlJobs",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "Pages",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CrawlJobId = table.Column<long>(type: "bigint", nullable: false),
                    Url = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false),
                    UrlHash = table.Column<byte[]>(type: "binary(32)", nullable: false, computedColumnSql: "CAST(HASHBYTES('SHA2_256', [Url]) AS binary(32))", stored: true),
                    Depth = table.Column<int>(type: "int", nullable: false),
                    TotalOutgoingLinks = table.Column<int>(type: "int", nullable: true),
                    InternalOutgoingLinks = table.Column<int>(type: "int", nullable: true),
                    DomainLinkRatio = table.Column<decimal>(type: "decimal(5,4)", precision: 5, scale: 4, nullable: true),
                    CrawledAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Pages_CrawlJobs_CrawlJobId",
                        column: x => x.CrawlJobId,
                        principalTable: "CrawlJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Edges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CrawlJobId = table.Column<long>(type: "bigint", nullable: false),
                    ParentPageId = table.Column<long>(type: "bigint", nullable: false),
                    ChildPageId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Edges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Edges_CrawlJobs_CrawlJobId",
                        column: x => x.CrawlJobId,
                        principalTable: "CrawlJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Edges_Pages_ChildPageId",
                        column: x => x.ChildPageId,
                        principalTable: "Pages",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Edges_Pages_ParentPageId",
                        column: x => x.ParentPageId,
                        principalTable: "Pages",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_CrawlJobs_CreatedAt",
                table: "CrawlJobs",
                column: "CreatedAt",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_Edges_ChildPageId",
                table: "Edges",
                column: "ChildPageId");

            migrationBuilder.CreateIndex(
                name: "IX_Edges_CrawlJobId_ParentPageId_ChildPageId",
                table: "Edges",
                columns: new[] { "CrawlJobId", "ParentPageId", "ChildPageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Edges_ParentPageId",
                table: "Edges",
                column: "ParentPageId");

            migrationBuilder.CreateIndex(
                name: "IX_Pages_CrawlJobId_UrlHash",
                table: "Pages",
                columns: new[] { "CrawlJobId", "UrlHash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Edges");

            migrationBuilder.DropTable(
                name: "Pages");

            migrationBuilder.DropIndex(
                name: "IX_CrawlJobs_CreatedAt",
                table: "CrawlJobs");

            migrationBuilder.DropColumn(
                name: "PagesCrawled",
                table: "CrawlJobs");

            migrationBuilder.DropColumn(
                name: "StartingDomain",
                table: "CrawlJobs");
        }
    }
}
