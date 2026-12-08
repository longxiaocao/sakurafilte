# -*- coding: utf-8 -*-
"""admin.productformview en-US 补齐 (zh 已注入)"""
import io

EN = r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts"

edits = [
    (
        "      error: {\n"
        "        data_has_been_modified_by: 'Data has been modified by another admin, Please refresh and retry',\n"
        "        product_already_exists_please: 'Product already exists, Please check the OEM number',",
        "      error: {\n"
        "        data_has_been_modified_by: 'Data has been modified by another admin, Please refresh and retry',\n"
        "        product_already_exists_please: 'Product already exists, Please check the OEM number',\n"
        "        mr1_format: 'MR.1 must be 1-10 alphanumeric characters',\n"
        "        load_failed: 'Failed to load product',\n"
        "        validation_failed: 'Form validation failed. Check OEM NO 1 and MR.1 format',\n"
        "        oem_no1_missing: 'OEM NO 1 is missing; cannot upload image',\n"
        "        slot_out_of_range: 'Detail image slot must be between 2 and 6 (current {slot})',",
    ),
    (
        "        slot_slot_uploaded: 'Slot {slot} Uploaded',\n"
        "        slot_slot_deleted: 'Slot {slot} Deleted',",
        "        slot_slot_uploaded: 'Detail image slot {slot} uploaded',\n"
        "        slot_slot_deleted: 'Detail image slot {slot} deleted',",
    ),
    (
        "        back_to_list: 'Back to List',\n"
        "        load_failed_subtitle: 'Failed to load product data. Please retry or go back to list.',",
        "        back_to_list: 'Back to List',\n"
        "        load_failed_subtitle: 'Failed to load product data. Please retry or go back to list.',\n"
        "        restore: 'Restore',\n"
        "        discard: 'Discard',\n"
        "        conflict_recover_title: 'Recover from data conflict',\n"
        "        restore_draft: 'Restore draft',\n"
        "        discard_draft: 'Discard draft',",
    ),
    (
        "      success: {\n"
        "        saved: 'Saved',\n"
        "        created: 'Created',",
        "      success: {\n"
        "        saved: 'Saved',\n"
        "        created: 'Created',\n"
        "        oem3_switched: 'OEM 3 switched. Re-upload the main image to match',\n"
        "        draft_restored: 'Local draft restored. Review it before saving again',\n"
        "        draft_discarded: 'Local draft discarded. Latest server data loaded',\n"
        "        main_image_staged: 'Main image staged; it will be saved with the product',\n"
        "        main_image_uploaded: 'Main image uploaded',\n"
        "        main_image_deleted: 'Main image deleted',\n"
        "        detail_image_staged: 'Detail image slot {slot} staged; it will be saved with the product',\n"
        "        dim_line_on: 'Dimension guides enabled',\n"
        "        dim_line_off: 'Dimension guides disabled',",
    ),
    (
        "      warning: {\n"
        "        please_first_save_product_then: 'Please first Save Product then Upload Image',",
        "      warning: {\n"
        "        please_first_save_product_then: 'Please first Save Product then Upload Image',\n"
        "        select_oem3_first: 'Select the OEM 3 linked to the main image first',",
    ),
    (
        "    productformview: {\n      error: {",
        "    productformview: {\n"
        "      confirm: {\n"
        "        oem3_switch_title: 'Switch main image OEM 3',\n"
        "        oem3_switch_body: 'Switching OEM 3 makes the existing main image (linked OEM 3: {oem3}) stop matching.\\n'\n"
        "          + 'The old image is not deleted automatically; re-uploading writes a new file named after the new OEM 3.\\n'\n"
        "          + 'Continue switching?',\n"
        "        continue_switch: 'Continue',\n"
        "      },\n"
        "      error: {",
    ),
]

s = io.open(EN, encoding="utf-8").read()
for old, new in edits:
    if s.count(old) != 1:
        raise SystemExit("anchor count=%d for %r" % (s.count(old), old[:70]))
    s = s.replace(old, new)
io.open(EN, "w", encoding="utf-8", newline="").write(s)
print("OK en-US")
