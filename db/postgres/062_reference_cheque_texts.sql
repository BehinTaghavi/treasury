-- The fixed texts printed on a cheque (owner's answer to Q14, 1 Dec 2026: «عبارت ها صحیح اند در فهرستی در اختیار کاربر صادر کننده چک
-- باشد. با توجه به بروکراسی حاکم در کشور فهرست قابل ویرایش و همچنین اضافه کردن آیتم جدید باشد»): a list of the Basic Information
-- catalogue (kind 'ChequeText'), edited like the other lists; reference-svc fills it with the five texts of Q14 when it is empty.
ALTER TABLE reference.catalogue_item DROP CONSTRAINT IF EXISTS catalogue_item_kind_check;
ALTER TABLE reference.catalogue_item ADD CONSTRAINT catalogue_item_kind_check
    CHECK (kind IN ('Currency', 'Country', 'Province', 'City', 'Bank', 'Reference', 'ChequeText'));
