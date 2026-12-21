# 本地化 CSV 工具

菜单：

- `UPandaGF/本地化/导入 CSV...`：解析 CSV、校验、生成项目 catalog + 语言表；
- `UPandaGF/本地化/校验 CSV...`：只校验不改文件。

CSV 格式（UTF-8）：

```csv
key,zh-Hans,en
settings.panel.title,系统设置,Settings
quest.gold,金币：{0},Gold: {0}
```

规则：

- 第一列固定为 `key`，其余列是语言码（BCP-47，如 `zh-Hans`、`en`、`ja`）；
- 同一个 key 不允许重复；
- 占位符只支持 `string.Format` 的数字形式（`{0}`、`{1}`、可选格式 `{0:0.0}`），同一 key 在各语言中的占位符集合必须一致；
- 空翻译产生警告，仍会写入空字符串。校验器以第一种语言的数字占位符编号为基准，跳过后续空值。若第一列译文为空，其他译文含 `{0}`，仍会因编号集合不一致而失败。
- 输出：`Assets/UPandaFrameworkLocalization/Resources/LocalizationProject/catalog.json` + `<locale>.json`；
- 导入后把 `UPGameRoot` Inspector 的 `localization.projectCatalogPath` 填为
  `LocalizationProject/catalog`，运行时会先加载内置表，再用项目表覆盖或新增语言。空字符串也会覆盖同名内置译文。若希望保留原文，请从对应的覆盖表中移除该条目。

生成过程对已存在文件走临时文件 + `File.Replace`，校验失败时不写任何文件。
