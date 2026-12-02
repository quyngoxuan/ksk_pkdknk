-- Chạy trên DB OHC thực tế của VPS; chỉ SELECT, không thay đổi hồ sơ.
SET @phr_id = 126966;
SELECT DATABASE() AS selected_database;
SELECT r.phr_id,r.code,r.patient_id,r.exam_id,r.status,s.phr_status_name,r.deleted
FROM phr_records r LEFT JOIN phr_status s ON s.phr_status_id=r.status WHERE r.phr_id=@phr_id;
SELECT r.phr_id,
 (p.address IS NOT NULL AND TRIM(p.address)<>'') AS patient_address_present,
 (i.current_accommodation IS NOT NULL AND TRIM(i.current_accommodation)<>'') AS current_address_present,
 (i.household IS NOT NULL AND TRIM(i.household)<>'') AS household_present
FROM phr_records r LEFT JOIN patient p ON p.patient_id=r.patient_id
LEFT JOIN id_infomation_table i ON i.id=(SELECT MAX(x.id) FROM id_infomation_table x WHERE x.patient_id=r.patient_id)
WHERE r.phr_id=@phr_id;
SELECT h.result_id,f.type,
 (f.heath_classification IS NOT NULL AND TRIM(f.heath_classification)<>'') AS final_classification_present,
 (f.heath_classification IN ('1','2','3','4','5')) AS final_classification_valid,
 (h.heath_classification_tmp IS NOT NULL) AS draft_classification_present
FROM heathcare_result h LEFT JOIN final_conclusion f ON f.result_id=h.result_id
WHERE h.phr_id=@phr_id ORDER BY h.result_id DESC,f.type;
SELECT TABLE_NAME,COLUMN_NAME,DATA_TYPE FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA=DATABASE() AND (
 LOWER(COLUMN_NAME) REGEXP 'ethnic|nation|province|district|ward|commune|occupation|career|signature|sign_|reason|payment|payer|classification|doi_tuong|dan_toc|nghe|chu_ky|ly_do'
 OR TABLE_NAME IN ('patient','phr_records','id_infomation_table','final_conclusion','conclusion'))
ORDER BY TABLE_NAME,ORDINAL_POSITION;
