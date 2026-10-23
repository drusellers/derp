using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Llm
{
    /// <inheritdoc />
    public partial class LlmManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "llm");

            migrationBuilder.CreateTable(
                name: "catalog_providers",
                schema: "llm",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Api = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Metadata = table.Column<string>(type: "jsonb", nullable: false),
                    Available = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_providers", x => x.Id);
                    table.UniqueConstraint("AK_catalog_providers_ProviderId", x => x.ProviderId);
                });

            migrationBuilder.CreateTable(
                name: "catalog_state",
                schema: "llm",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    ContentHash = table.Column<string>(type: "text", nullable: true),
                    LastSuccess = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastAttempt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastFailure = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_state", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "profiles",
                schema: "llm",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EnvironmentName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles", x => x.Id);
                    table.UniqueConstraint("AK_profiles_Id_EnvironmentName", x => new { x.Id, x.EnvironmentName });
                });

            migrationBuilder.CreateTable(
                name: "catalog_models",
                schema: "llm",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ModelId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Metadata = table.Column<string>(type: "jsonb", nullable: false),
                    InputPrice = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: true),
                    OutputPrice = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: true),
                    CacheReadPrice = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: true),
                    CacheWritePrice = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: true),
                    TextOutput = table.Column<bool>(type: "boolean", nullable: false),
                    Available = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_models", x => x.Id);
                    table.UniqueConstraint("AK_catalog_models_ProviderId_ModelId", x => new { x.ProviderId, x.ModelId });
                    table.CheckConstraint("catalog_prices_nonnegative", "\"InputPrice\" >= 0 AND \"OutputPrice\" >= 0 AND \"CacheReadPrice\" >= 0 AND \"CacheWritePrice\" >= 0");
                    table.ForeignKey(
                        name: "FK_catalog_models_catalog_providers_ProviderId",
                        column: x => x.ProviderId,
                        principalSchema: "llm",
                        principalTable: "catalog_providers",
                        principalColumn: "ProviderId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "environment_defaults",
                schema: "llm",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EnvironmentName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_environment_defaults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_environment_defaults_profiles_ProfileId_EnvironmentName",
                        columns: x => new { x.ProfileId, x.EnvironmentName },
                        principalSchema: "llm",
                        principalTable: "profiles",
                        principalColumns: new[] { "Id", "EnvironmentName" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "approved_models",
                schema: "llm",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EnvironmentName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Provider = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    ModelId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CatalogProviderId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Overrides = table.Column<string>(type: "jsonb", nullable: false),
                    IsApproved = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approved_models", x => x.Id);
                    table.UniqueConstraint("AK_approved_models_Id_EnvironmentName", x => new { x.Id, x.EnvironmentName });
                    table.CheckConstraint("approved_provider", "\"Provider\" IN ('openai','kimi','jev')");
                    table.ForeignKey(
                        name: "FK_approved_models_catalog_models_CatalogProviderId_ModelId",
                        columns: x => new { x.CatalogProviderId, x.ModelId },
                        principalSchema: "llm",
                        principalTable: "catalog_models",
                        principalColumns: new[] { "ProviderId", "ModelId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "profile_entries",
                schema: "llm",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EnvironmentName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedModelId = table.Column<Guid>(type: "uuid", nullable: false),
                    Alias = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Effort = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profile_entries", x => x.Id);
                    table.CheckConstraint("profile_role", "\"Role\" IN ('systemone','systemtwo')");
                    table.ForeignKey(
                        name: "FK_profile_entries_approved_models_ApprovedModelId_Environment~",
                        columns: x => new { x.ApprovedModelId, x.EnvironmentName },
                        principalSchema: "llm",
                        principalTable: "approved_models",
                        principalColumns: new[] { "Id", "EnvironmentName" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profile_entries_profiles_ProfileId_EnvironmentName",
                        columns: x => new { x.ProfileId, x.EnvironmentName },
                        principalSchema: "llm",
                        principalTable: "profiles",
                        principalColumns: new[] { "Id", "EnvironmentName" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_approved_models_CatalogProviderId_ModelId",
                schema: "llm",
                table: "approved_models",
                columns: new[] { "CatalogProviderId", "ModelId" });

            migrationBuilder.CreateIndex(
                name: "IX_approved_models_EnvironmentName_Provider_Endpoint_ModelId",
                schema: "llm",
                table: "approved_models",
                columns: new[] { "EnvironmentName", "Provider", "Endpoint", "ModelId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_catalog_state_SourceUrl",
                schema: "llm",
                table: "catalog_state",
                column: "SourceUrl",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_environment_defaults_EnvironmentName",
                schema: "llm",
                table: "environment_defaults",
                column: "EnvironmentName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_environment_defaults_ProfileId_EnvironmentName",
                schema: "llm",
                table: "environment_defaults",
                columns: new[] { "ProfileId", "EnvironmentName" });

            migrationBuilder.CreateIndex(
                name: "IX_profile_entries_ApprovedModelId_EnvironmentName",
                schema: "llm",
                table: "profile_entries",
                columns: new[] { "ApprovedModelId", "EnvironmentName" });

            migrationBuilder.CreateIndex(
                name: "IX_profile_entries_ProfileId",
                schema: "llm",
                table: "profile_entries",
                column: "ProfileId",
                unique: true,
                filter: "\"Role\" = 'systemone'");

            migrationBuilder.CreateIndex(
                name: "IX_profile_entries_ProfileId_Alias",
                schema: "llm",
                table: "profile_entries",
                columns: new[] { "ProfileId", "Alias" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_profile_entries_ProfileId_EnvironmentName",
                schema: "llm",
                table: "profile_entries",
                columns: new[] { "ProfileId", "EnvironmentName" });

            migrationBuilder.CreateIndex(
                name: "IX_profiles_EnvironmentName_NormalizedName",
                schema: "llm",
                table: "profiles",
                columns: new[] { "EnvironmentName", "NormalizedName" },
                unique: true);
            migrationBuilder.Sql("""
                CREATE FUNCTION llm.check_system_one() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE target uuid;
                BEGIN
                  IF TG_TABLE_NAME = 'profiles' THEN target := NEW."Id";
                  ELSIF TG_OP = 'DELETE' THEN target := OLD."ProfileId";
                  ELSE target := NEW."ProfileId"; END IF;
                  IF EXISTS (SELECT 1 FROM llm.profiles WHERE "Id" = target AND "IsActive")
                     AND (SELECT count(*) FROM llm.profile_entries WHERE "ProfileId" = target AND "Role" = 'systemone') <> 1
                  THEN RAISE EXCEPTION 'Active profiles require exactly one System One' USING ERRCODE = '23514'; END IF;
                  IF TG_TABLE_NAME = 'profile_entries' THEN
                    IF TG_OP = 'UPDATE' AND OLD."ProfileId" <> NEW."ProfileId" THEN
                      IF EXISTS (SELECT 1 FROM llm.profiles WHERE "Id" = OLD."ProfileId" AND "IsActive")
                         AND (SELECT count(*) FROM llm.profile_entries WHERE "ProfileId" = OLD."ProfileId" AND "Role" = 'systemone') <> 1
                      THEN RAISE EXCEPTION 'Active profiles require exactly one System One' USING ERRCODE = '23514'; END IF;
                    END IF;
                  END IF;
                  RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER profile_system_one AFTER INSERT OR UPDATE ON llm.profiles
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION llm.check_system_one();
                CREATE CONSTRAINT TRIGGER entry_system_one AFTER INSERT OR UPDATE OR DELETE ON llm.profile_entries
                  DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION llm.check_system_one();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER profile_system_one ON llm.profiles; DROP TRIGGER entry_system_one ON llm.profile_entries; DROP FUNCTION llm.check_system_one();");
            migrationBuilder.DropTable(
                name: "catalog_state",
                schema: "llm");

            migrationBuilder.DropTable(
                name: "environment_defaults",
                schema: "llm");

            migrationBuilder.DropTable(
                name: "profile_entries",
                schema: "llm");

            migrationBuilder.DropTable(
                name: "approved_models",
                schema: "llm");

            migrationBuilder.DropTable(
                name: "profiles",
                schema: "llm");

            migrationBuilder.DropTable(
                name: "catalog_models",
                schema: "llm");

            migrationBuilder.DropTable(
                name: "catalog_providers",
                schema: "llm");
        }
    }
}
