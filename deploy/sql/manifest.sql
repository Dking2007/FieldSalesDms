-- Bản kê của một CSDL FieldSalesDms để so bản sao lưu với bản gốc (backup.sh, restore.sh, test BackupRestoreTests).
-- Trả đúng một dòng JSON: số dòng chính xác của MỌI bảng trong schema public (xếp theo tên),
-- Id và Hash cuối của nhật ký sửa đổi. Không có thời điểm hay tên máy, để hai CSDL giống nhau cho ra đúng cùng một chuỗi.
SELECT json_build_object(
    'counts', (
        SELECT json_object_agg(t.table_name,
                   (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM public.%I', t.table_name), false, true, '')))[1]::text::bigint
                   ORDER BY t.table_name)
        FROM information_schema.tables t
        WHERE t.table_schema = 'public' AND t.table_type = 'BASE TABLE'),
    'audit_last_id', (SELECT max("Id") FROM "AuditLogs"),
    'audit_last_hash', (SELECT "Hash" FROM "AuditLogs" ORDER BY "Id" DESC LIMIT 1)
)::text;
