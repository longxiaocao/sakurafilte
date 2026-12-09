"""一次性修复脚本: en-US.ts 被批量错误替换污染的 48 条翻译值.

背景: en-US.ts 中大量英文翻译值混入中文片段与 [EN] 标记, 例如
    remove_columns: 'Remove 该columns'          → Remove these columns
    brand_length:   'Brand 名 Length 不能超过 100' → Brand must not exceed 100 characters
    add_product:    'Add Product 名 1'          → Add Product Name 1
这类值会让英文用户直接看到中文, 而既有 i18n 测试只校验"未解析的 i18n key",
不校验"值是中文", 所以长期未被发现。

做法: 按 (行号, 原值片段, 新值片段) 精确替换, 任一条未命中即中止且不写文件,
      避免行号漂移时误改其它条目。
"""
import io
import sys

PATH = 'src/i18n/locales/en-US.ts'

FIXES = [
    (61, 'Remove 该columns', 'Remove these columns'),
    (65, '该Product in Compare List', 'This product is already in the compare list'),
    (85, '(可Empty)', '(optional)'),
    (104, 'Engine Brand Length 不能超过 200', 'Engine brand must not exceed 200 characters'),
    (264, '[EN] 大小', 'Size'),
    (522, '(可Empty)', '(optional)'),
    (523, '(可Empty)', '(optional)'),
    (524, 'Select 4 大类之一', 'Select one of the 4 categories'),
    (542, 'Machine Model Brand Length 不能超过 200', 'Machine model brand must not exceed 200 characters'),
    (611, '(可Empty)', '(optional)'),
    (630, 'Media Name Length 不能超过 100', 'Media name must not exceed 100 characters'),
    (673, 'Brand 名 cannot be empty', 'Brand must not be empty'),
    (674, 'Brand 名 Length 不能超过 100', 'Brand must not exceed 100 characters'),
    (706, 'OEM 3 Length 不能超过 200', 'OEM 3 must not exceed 200 characters'),
    (749, 'On 启Auto Refresh', 'Turn on auto refresh'),
    (750, 'Refresh 间隔', 'Refresh interval'),
    (767, '[EN] Ready', 'Ready'),
    (785, '⚠ 严重Alert', '⚠ Critical Alert'),
    (788, '[EN] 存活', 'Alive'),
    (790, '[EN] appsettings.json (兜底)', 'appsettings.json (fallback)'),
    (928, 'Add Product 名 1', 'Add Product Name 1'),
    (939, 'Add Product 名 1', 'Add Product Name 1'),
    (940, 'Edit Product 名 1', 'Edit Product Name 1'),
    (944, 'Product Name 1 Length 不能超过 200', 'Product Name 1 must not exceed 200 characters'),
    (963, 'Add Product 名 2', 'Add Product Name 2'),
    (973, 'Add Product 名 2', 'Add Product Name 2'),
    (974, 'Edit Product 名 2', 'Edit Product Name 2'),
    (978, 'Product Name 2 Length 不能超过 200', 'Product Name 2 must not exceed 200 characters'),
    (1000, '新Value', 'New Value'),
    (1074, '[EN] 变更历史', 'Change History'),
    (1148, 'Type Length 不能超过 50', 'Type must not exceed 50 characters'),
    (1161, '新Password', 'New Password'),
    (1172, 'Action 员 (operator)', 'Operator (operator)'),
    (1206, 'Password At least 8 pcs 字符', 'Password must be at least 8 characters'),
    (1207, '新Password At least 8 pcs 字符', 'New password must be at least 8 characters'),
    (1442, '吗? (软 Delete, 可in', '? (soft delete, can be restored)'),
    (1454, '不 Cancel', "Don't cancel"),
    (1456, '[EN] 不限', 'Unlimited'),
    (1462, '[EN] 全名', 'Full Name'),
    (1480, 'Drag 以 Sort Order', 'Drag to set sort order'),
    (1482, 'Search 任一Field', 'Search any field'),
    (1484, '[EN] 故障', 'Fault'),
    (1498, '无活跃Task 可 Cancel', 'No active task to cancel'),
    (1500, '检测', 'Detecting'),
    (1590, '> No data, Click Right 上', '> No data, use the button at the top right to'),
    (1898, '已切换到中文', 'Switched to Chinese'),
    (2103, '中', 'ZH'),
    (2105, '中文', 'Chinese'),
]


def main() -> int:
    with io.open(PATH, encoding='utf-8') as f:
        lines = f.read().split('\n')

    fail = 0
    for ln, old, new in FIXES:
        idx = ln - 1
        if old not in lines[idx]:
            print('MISS L%d: expect %r, actual %r' % (ln, old, lines[idx].strip()[:80]))
            fail += 1
        else:
            lines[idx] = lines[idx].replace(old, new, 1)

    if fail:
        print('\n%d 条未命中, 已中止 (未写文件)' % fail)
        return 1

    with io.open(PATH, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(lines))
    print('OK: fixed %d entries' % len(FIXES))
    return 0


if __name__ == '__main__':
    sys.exit(main())
