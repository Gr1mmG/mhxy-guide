# 梦幻西游科举题库

`keju.sqlite3` 是独立的 SQLite 数据库，包含原网页 3 张题表中的 2,824 条有效记录，以及 1 条根据用户截图补录的题目，共 9 类。原网页的同题不同答案均保留，37 道图片题只提供题干和答案。

- `questions` 存放类别、题干和答案。对于原网页题目，`source_table` 和 `source_row` 分别是原网页的表序号和表内行号，均从 1 开始，行号包含表头。
- `sources` 存放原文地址、署名和发布日期。

用 SQLite 工具打开数据库文件。下面的查询会在题干和答案中搜索「三星堆」。

```sql
SELECT category, question, answer
FROM questions
WHERE instr(question, '三星堆') > 0 OR instr(answer, '三星堆') > 0
ORDER BY id;
```

题库为 2024 年 10 月版，网页发布于 2024 年 11 月 13 日。[17173 原文](https://news.17173.com/content/11132024/030602955.shtml)

补录题为五色旗盒任务领取人，答案为觉岸，答题来源见数据库内的 `sources`。[答案依据](https://xyq.17173.com/content/03232025/215410393.shtml)
