using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FieldSalesDms.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditHashChain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Hash",
                table: "AuditLogs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PrevHash",
                table: "AuditLogs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            // Công thức băm dùng chung cho trigger và deploy/sql/verify-audit-chain.sql. Giờ đổi về UTC trước khi in để không phụ thuộc TimeZone của phiên.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION fieldsales_audit_hash(prev text, at timestamptz, uid uuid, entity text, akey text, action text, oldv jsonb, newv jsonb, reason text)
                RETURNS text LANGUAGE sql STABLE AS $f$
                  SELECT encode(sha256(convert_to(
                    coalesce(prev, '') || E'\x1f' || to_char(at AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US') || E'\x1f' ||
                    coalesce(uid::text, '') || E'\x1f' || entity || E'\x1f' || akey || E'\x1f' || action || E'\x1f' ||
                    coalesce(oldv::text, '') || E'\x1f' || coalesce(newv::text, '') || E'\x1f' || coalesce(reason, ''), 'UTF8')), 'hex')
                $f$;
                """);

            // Tính băm cho các dòng đã có, theo thứ tự Id (một lần)
            migrationBuilder.Sql("""
                DO $d$
                DECLARE r record; prev text := NULL; h text;
                BEGIN
                  FOR r IN SELECT * FROM "AuditLogs" ORDER BY "Id" LOOP
                    h := fieldsales_audit_hash(prev, r."AtUtc", r."UserId", r."Entity", r."Key", r."Action", r."OldValues", r."NewValues", r."Reason");
                    UPDATE "AuditLogs" SET "PrevHash" = prev, "Hash" = h WHERE "Id" = r."Id";
                    prev := h;
                  END LOOP;
                END $d$;
                """);

            // Thêm dòng: khóa advisory theo giao dịch để các giao dịch nối chuỗi lần lượt; cấp Id sau khi giữ khóa để thứ tự Id đúng thứ tự nối
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION audit_log_hash() RETURNS trigger LANGUAGE plpgsql AS $f$
                DECLARE prev text;
                BEGIN
                  PERFORM pg_advisory_xact_lock(1651, 61);
                  NEW."Id" := nextval(pg_get_serial_sequence('"AuditLogs"', 'Id'));
                  SELECT "Hash" INTO prev FROM "AuditLogs" ORDER BY "Id" DESC LIMIT 1;
                  NEW."PrevHash" := prev;
                  NEW."Hash" := fieldsales_audit_hash(prev, NEW."AtUtc", NEW."UserId", NEW."Entity", NEW."Key", NEW."Action", NEW."OldValues", NEW."NewValues", NEW."Reason");
                  RETURN NEW;
                END $f$;
                CREATE TRIGGER audit_log_hash BEFORE INSERT ON "AuditLogs" FOR EACH ROW EXECUTE FUNCTION audit_log_hash();
                """);

            // Lớp chặn thứ hai ngoài AuditInterceptor: không sửa, không xóa; RetentionJob xóa nhật ký quá 5 năm bằng SET LOCAL fieldsales.retention = 'on'
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION audit_log_no_change() RETURNS trigger LANGUAGE plpgsql AS $f$
                BEGIN
                  IF TG_OP = 'DELETE' AND current_setting('fieldsales.retention', true) = 'on' THEN RETURN OLD; END IF;
                  RAISE EXCEPTION 'Nhật ký sửa đổi chỉ được thêm, không được sửa hay xóa.' USING ERRCODE = 'P0001';
                END $f$;
                CREATE TRIGGER audit_log_no_change BEFORE UPDATE OR DELETE ON "AuditLogs" FOR EACH ROW EXECUTE FUNCTION audit_log_no_change();
                CREATE TRIGGER audit_log_no_truncate BEFORE TRUNCATE ON "AuditLogs" FOR EACH STATEMENT EXECUTE FUNCTION audit_log_no_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS audit_log_no_truncate ON "AuditLogs";
                DROP TRIGGER IF EXISTS audit_log_no_change ON "AuditLogs";
                DROP TRIGGER IF EXISTS audit_log_hash ON "AuditLogs";
                DROP FUNCTION IF EXISTS audit_log_no_change();
                DROP FUNCTION IF EXISTS audit_log_hash();
                DROP FUNCTION IF EXISTS fieldsales_audit_hash(text, timestamptz, uuid, text, text, text, jsonb, jsonb, text);
                """);

            migrationBuilder.DropColumn(
                name: "Hash",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "PrevHash",
                table: "AuditLogs");
        }
    }
}
