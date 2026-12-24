-- Kiểm chuỗi băm nhật ký sửa đổi (security.md, operations-security §2.10).
-- Duyệt "AuditLogs" theo Id tăng dần, tính lại băm bằng fieldsales_audit_hash (tạo trong migration AddAuditHashChain)
-- và so: Hash của dòng = băm tính lại; PrevHash của dòng = Hash của dòng liền trước (trừ dòng đầu còn giữ, vì nhật ký quá 5 năm có thể đã xóa).
-- Trả đúng một dòng: first_broken_id (null nếu liền mạch), last_id, last_hash. Dùng chung cho AuditChainVerifier và restore.sh.
WITH c AS (
    SELECT "Id", "PrevHash", "Hash",
           fieldsales_audit_hash("PrevHash", "AtUtc", "UserId", "Entity", "Key", "Action", "OldValues", "NewValues", "Reason") AS calc,
           lag("Hash") OVER (ORDER BY "Id") AS before_hash,
           row_number() OVER (ORDER BY "Id") AS rn
    FROM "AuditLogs"
)
SELECT (SELECT min("Id") FROM c
         WHERE "Hash" IS DISTINCT FROM calc OR (rn > 1 AND "PrevHash" IS DISTINCT FROM before_hash)) AS first_broken_id,
       (SELECT max("Id") FROM c) AS last_id,
       (SELECT "Hash" FROM c ORDER BY "Id" DESC LIMIT 1) AS last_hash;
