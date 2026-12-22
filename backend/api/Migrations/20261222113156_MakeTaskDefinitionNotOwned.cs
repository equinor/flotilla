using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Api.Migrations
{
    /// <inheritdoc />
    public partial class MakeTaskDefinitionNotOwned : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TaskDefinitions",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    TagId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RobotPose_Position_X = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Position_Y = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Position_Z = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Orientation_X = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Orientation_Y = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Orientation_Z = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Orientation_W = table.Column<float>(type: "real", nullable: false),
                    TargetPosition_X = table.Column<float>(type: "real", nullable: false),
                    TargetPosition_Y = table.Column<float>(type: "real", nullable: false),
                    TargetPosition_Z = table.Column<float>(type: "real", nullable: false),
                    ZoomDescription_ObjectWidth = table.Column<double>(type: "double precision", nullable: true),
                    ZoomDescription_ObjectHeight = table.Column<double>(type: "double precision", nullable: true),
                    AnalysisTypes = table.Column<string[]>(type: "text[]", nullable: false),
                    SensorType = table.Column<string>(type: "text", nullable: false),
                    VideoDuration = table.Column<float>(type: "real", nullable: true),
                    AcousticInspectionMetadata_FrequencyFrom = table.Column<float>(type: "real", nullable: true),
                    AcousticInspectionMetadata_FrequencyTo = table.Column<float>(type: "real", nullable: true),
                    AcousticInspectionMetadata_SnrValueThreshold = table.Column<float>(type: "real", nullable: true),
                    AcousticInspectionMetadata_DetectionType = table.Column<string>(type: "text", nullable: true),
                    AcousticInspectionMetadata_Roi_X = table.Column<int>(type: "integer", nullable: true),
                    AcousticInspectionMetadata_Roi_Y = table.Column<int>(type: "integer", nullable: true),
                    AcousticInspectionMetadata_Roi_Width = table.Column<int>(type: "integer", nullable: true),
                    AcousticInspectionMetadata_Roi_Height = table.Column<int>(type: "integer", nullable: true),
                    MissionDefinitionId = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskDefinitions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaskDefinitions_MissionDefinitions_MissionDefinitionId",
                        column: x => x.MissionDefinitionId,
                        principalTable: "MissionDefinitions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_TaskDefinitions_MissionDefinitionId",
                table: "TaskDefinitions",
                column: "MissionDefinitionId");

            migrationBuilder.Sql(
                """
                INSERT INTO "TaskDefinitions" (
                    "Id",
                    "TagId",
                    "Description",
                    "RobotPose_Position_X",
                    "RobotPose_Position_Y",
                    "RobotPose_Position_Z",
                    "RobotPose_Orientation_X",
                    "RobotPose_Orientation_Y",
                    "RobotPose_Orientation_Z",
                    "RobotPose_Orientation_W",
                    "TargetPosition_X",
                    "TargetPosition_Y",
                    "TargetPosition_Z",
                    "ZoomDescription_ObjectWidth",
                    "ZoomDescription_ObjectHeight",
                    "AnalysisTypes",
                    "SensorType",
                    "VideoDuration",
                    "AcousticInspectionMetadata_FrequencyFrom",
                    "AcousticInspectionMetadata_FrequencyTo",
                    "AcousticInspectionMetadata_SnrValueThreshold",
                    "AcousticInspectionMetadata_DetectionType",
                    "AcousticInspectionMetadata_Roi_X",
                    "AcousticInspectionMetadata_Roi_Y",
                    "AcousticInspectionMetadata_Roi_Width",
                    "AcousticInspectionMetadata_Roi_Height",
                    "MissionDefinitionId"
                )
                SELECT
                    gen_random_uuid()::text,
                    "TagId",
                    "Description",
                    "RobotPose_Position_X",
                    "RobotPose_Position_Y",
                    "RobotPose_Position_Z",
                    "RobotPose_Orientation_X",
                    "RobotPose_Orientation_Y",
                    "RobotPose_Orientation_Z",
                    "RobotPose_Orientation_W",
                    "TargetPosition_X",
                    "TargetPosition_Y",
                    "TargetPosition_Z",
                    "ZoomDescription_ObjectWidth",
                    "ZoomDescription_ObjectHeight",
                    "AnalysisTypes",
                    "SensorType",
                    "VideoDuration",
                    "AcousticInspectionMetadata_FrequencyFrom",
                    "AcousticInspectionMetadata_FrequencyTo",
                    "AcousticInspectionMetadata_SnrValueThreshold",
                    "AcousticInspectionMetadata_DetectionType",
                    "AcousticInspectionMetadata_Roi_X",
                    "AcousticInspectionMetadata_Roi_Y",
                    "AcousticInspectionMetadata_Roi_Width",
                    "AcousticInspectionMetadata_Roi_Height",
                    "MissionDefinitionId"
                FROM "TaskDefinition"
                ORDER BY "MissionDefinitionId", "Index";
                """
            );

            migrationBuilder.DropTable(
                name: "TaskDefinition");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TaskDefinition",
                columns: table => new
                {
                    MissionDefinitionId = table.Column<string>(type: "text", nullable: false),
                    Index = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AnalysisTypes = table.Column<string[]>(type: "text[]", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    SensorType = table.Column<string>(type: "text", nullable: false),
                    TagId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VideoDuration = table.Column<float>(type: "real", nullable: true),
                    AcousticInspectionMetadata_DetectionType = table.Column<string>(type: "text", nullable: true),
                    AcousticInspectionMetadata_FrequencyFrom = table.Column<float>(type: "real", nullable: true),
                    AcousticInspectionMetadata_FrequencyTo = table.Column<float>(type: "real", nullable: true),
                    AcousticInspectionMetadata_SnrValueThreshold = table.Column<float>(type: "real", nullable: true),
                    AcousticInspectionMetadata_Roi_Height = table.Column<int>(type: "integer", nullable: true),
                    AcousticInspectionMetadata_Roi_Width = table.Column<int>(type: "integer", nullable: true),
                    AcousticInspectionMetadata_Roi_X = table.Column<int>(type: "integer", nullable: true),
                    AcousticInspectionMetadata_Roi_Y = table.Column<int>(type: "integer", nullable: true),
                    RobotPose_Orientation_W = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Orientation_X = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Orientation_Y = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Orientation_Z = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Position_X = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Position_Y = table.Column<float>(type: "real", nullable: false),
                    RobotPose_Position_Z = table.Column<float>(type: "real", nullable: false),
                    TargetPosition_X = table.Column<float>(type: "real", nullable: false),
                    TargetPosition_Y = table.Column<float>(type: "real", nullable: false),
                    TargetPosition_Z = table.Column<float>(type: "real", nullable: false),
                    ZoomDescription_ObjectHeight = table.Column<double>(type: "double precision", nullable: true),
                    ZoomDescription_ObjectWidth = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskDefinition", x => new { x.MissionDefinitionId, x.Index });
                    table.ForeignKey(
                        name: "FK_TaskDefinition_MissionDefinitions_MissionDefinitionId",
                        column: x => x.MissionDefinitionId,
                        principalTable: "MissionDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql(
                """
                INSERT INTO "TaskDefinition" (
                    "MissionDefinitionId",
                    "Index",
                    "AnalysisTypes",
                    "Description",
                    "SensorType",
                    "TagId",
                    "VideoDuration",
                    "AcousticInspectionMetadata_DetectionType",
                    "AcousticInspectionMetadata_FrequencyFrom",
                    "AcousticInspectionMetadata_FrequencyTo",
                    "AcousticInspectionMetadata_SnrValueThreshold",
                    "AcousticInspectionMetadata_Roi_Height",
                    "AcousticInspectionMetadata_Roi_Width",
                    "AcousticInspectionMetadata_Roi_X",
                    "AcousticInspectionMetadata_Roi_Y",
                    "RobotPose_Orientation_W",
                    "RobotPose_Orientation_X",
                    "RobotPose_Orientation_Y",
                    "RobotPose_Orientation_Z",
                    "RobotPose_Position_X",
                    "RobotPose_Position_Y",
                    "RobotPose_Position_Z",
                    "TargetPosition_X",
                    "TargetPosition_Y",
                    "TargetPosition_Z",
                    "ZoomDescription_ObjectHeight",
                    "ZoomDescription_ObjectWidth"
                )
                SELECT
                    "MissionDefinitionId",
                    (ROW_NUMBER() OVER (PARTITION BY "MissionDefinitionId" ORDER BY "Id") - 1)::integer,
                    "AnalysisTypes",
                    "Description",
                    "SensorType",
                    "TagId",
                    "VideoDuration",
                    "AcousticInspectionMetadata_DetectionType",
                    "AcousticInspectionMetadata_FrequencyFrom",
                    "AcousticInspectionMetadata_FrequencyTo",
                    "AcousticInspectionMetadata_SnrValueThreshold",
                    "AcousticInspectionMetadata_Roi_Height",
                    "AcousticInspectionMetadata_Roi_Width",
                    "AcousticInspectionMetadata_Roi_X",
                    "AcousticInspectionMetadata_Roi_Y",
                    "RobotPose_Orientation_W",
                    "RobotPose_Orientation_X",
                    "RobotPose_Orientation_Y",
                    "RobotPose_Orientation_Z",
                    "RobotPose_Position_X",
                    "RobotPose_Position_Y",
                    "RobotPose_Position_Z",
                    "TargetPosition_X",
                    "TargetPosition_Y",
                    "TargetPosition_Z",
                    "ZoomDescription_ObjectHeight",
                    "ZoomDescription_ObjectWidth"
                FROM "TaskDefinitions"
                WHERE "MissionDefinitionId" IS NOT NULL;
                """
            );

            migrationBuilder.DropTable(
                name: "TaskDefinitions");
        }
    }
}
