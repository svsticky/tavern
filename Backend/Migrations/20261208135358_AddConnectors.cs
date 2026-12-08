using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Backend.Migrations
{
    /// <inheritdoc />
    public partial class AddConnectors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Connectors",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    DryRun = table.Column<bool>(type: "boolean", nullable: false),
                    AllowMemberOverride = table.Column<bool>(type: "boolean", nullable: false),
                    ConfigurationJson = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Connectors", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ConnectorOutboxTasks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ConnectorId = table.Column<long>(type: "bigint", nullable: false),
                    TaskType = table.Column<int>(type: "integer", nullable: false),
                    GroupId = table.Column<long>(type: "bigint", nullable: true),
                    GroupConnectionId = table.Column<long>(type: "bigint", nullable: true),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExternalGroupIdentifier = table.Column<string>(type: "text", nullable: true),
                    ExternalMemberIdentifier = table.Column<string>(type: "text", nullable: true),
                    OldExternalMemberIdentifier = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RetryCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConnectorOutboxTasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConnectorOutboxTasks_Connectors_ConnectorId",
                        column: x => x.ConnectorId,
                        principalTable: "Connectors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GroupConnectorConnections",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    GroupId = table.Column<long>(type: "bigint", nullable: false),
                    ConnectorId = table.Column<long>(type: "bigint", nullable: false),
                    ExternalIdentifier = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    MetadataJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupConnectorConnections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GroupConnectorConnections_Connectors_ConnectorId",
                        column: x => x.ConnectorId,
                        principalTable: "Connectors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupConnectorConnections_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MemberConnectorConnections",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConnectorId = table.Column<long>(type: "bigint", nullable: false),
                    ExternalIdentifier = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ExternalAccountId = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    MetadataJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemberConnectorConnections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MemberConnectorConnections_Connectors_ConnectorId",
                        column: x => x.ConnectorId,
                        principalTable: "Connectors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MemberConnectorConnections_Members_MemberId",
                        column: x => x.MemberId,
                        principalTable: "Members",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConnectorOutboxTasks_ConnectorId_NextAttemptAt",
                table: "ConnectorOutboxTasks",
                columns: new[] { "ConnectorId", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Connectors_Name",
                table: "Connectors",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GroupConnectorConnections_ConnectorId_ExternalIdentifier",
                table: "GroupConnectorConnections",
                columns: new[] { "ConnectorId", "ExternalIdentifier" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GroupConnectorConnections_GroupId",
                table: "GroupConnectorConnections",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_MemberConnectorConnections_ConnectorId_ExternalIdentifier",
                table: "MemberConnectorConnections",
                columns: new[] { "ConnectorId", "ExternalIdentifier" },
                unique: true,
                filter: "\"ExternalIdentifier\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MemberConnectorConnections_MemberId_ConnectorId",
                table: "MemberConnectorConnections",
                columns: new[] { "MemberId", "ConnectorId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConnectorOutboxTasks");

            migrationBuilder.DropTable(
                name: "GroupConnectorConnections");

            migrationBuilder.DropTable(
                name: "MemberConnectorConnections");

            migrationBuilder.DropTable(
                name: "Connectors");
        }
    }
}
