// 同一份计算用于离线页面、导出和无界面测试。计分对象是一次行动中实际成立的结果。
const Budget = (() => {
  const factors = { A: "发动条件", F: "使用机会", R: "应对压力", C: "自身风险" };

  function profile(move, branch) {
    return branch.noRisk ? {...move.budget, C: 0} : move.budget || {};
  }

  function score(model, move, branch, omitted = null) {
    const ids = new Set(branch.results);
    ids.delete(omitted);
    const points = [...ids].map(key => model.types[key].points);
    const direct = points.reduce((sum, n) => sum + n, 0);
    const primary = Math.max(0, ...points);
    const extra = Math.min(model.extraLimit, direct - primary);
    const { A, F, R, C } = profile(move, branch);
    const value = direct ? Math.max(0, primary + extra + A + F + R - C) : 0;
    return { direct, primary, extra, value };
  }

  function peak(model, role) {
    if (role.moves.some(move => move.delegates)) return null;
    return Math.max(...role.moves.flatMap(move =>
      move.cases.map(branch => score(model, move, branch).value)
    ));
  }

  function adjust(role, move, key, n) {
    if (!Object.hasOwn(factors, key) || !Number.isInteger(n) || n < 0 || n > 2)
      throw new RangeError("Invalid budget setting");
    for (const other of role.moves)
      if (other === move || (key === "F" && other.resourceKey === move.resourceKey))
        other.budget[key] = n;
  }

  function breakdown(model, move, branch) {
    const current = score(model, move, branch);
    return Object.entries(move.groups).map(([key, ops]) => {
      const type = model.types[key];
      const included = branch.results.includes(key);
      const without = included ? score(model, move, branch, key).value : current.value;
      return { ...type, key, ops, included, delta: current.value - without };
    });
  }

  const percent = (n, base) => n == null ? "" : Number((n * 100 / base).toFixed(1)) + "%";

  // 每个分支一行。多行是同一招的不同条件，绝不把它们相加。
  function table(model, roles) {
    const rows = [["身份", "职责", "用途", "动作", "局面", "发动", "直接结果", "直接点 D",
      "主项 P", "附项 B", ...Object.values(factors), "局面分", "角色上限", "本侧参考",
      "上限占用", "个人资源", "基线", "意图", "触发", "代价", "反制", "观察终点",
      "归并理由", "结果与步骤", "源码定位", "身份 ID", "动作 ID", "证据"]];
    for (const role of roles) {
      const best = peak(model, role);
      const ref = model.reference[role.kind];
      for (const m of role.moves) {
        const groups = Object.entries(m.groups).map(([id, ops]) =>
          model.types[id].name + " ← " + ops.join(" + ")).join(" | ");
        const sources = m.atoms.map(a => a.op + " → " + a.source).join(" | ");
        for (const branch of m.cases) {
          const s = score(model, m, branch);
          const effects = branch.results.map(k => model.types[k].name + " " + model.types[k].points);
          rows.push([role.name, role.duty, m.purpose, m.name, branch.name, branch.used ? "是" : "否",
            effects.join(" + ") || "无", s.direct, s.primary, s.extra,
            ...Object.keys(factors).map(k => profile(m,branch)[k] ?? ""), s.value, best ?? "依本轮技能", ref,
            percent(best, ref), m.resourceKey, m.baseline, m.intent, m.trigger, m.cost, m.counter, m.metric,
            m.reason, groups, sources, role.id, m.id, "设计估值"]);
        }
      }
    }
    return rows;
  }

  // 逐条查回源代码。每个动作内同组只标一次基准点，是否计入由局面表决定。
  function atomTable(model, roles) {
    const rows = [["身份", "职责", "意图", "动作", "操作", "效果", "机制", "结果类型", "组内基准点（仅首行）",
      "计量依据", "计入的局面", "源码定位", "身份 ID", "动作 ID", "类型 ID"]];
    for (const role of roles) for (const move of role.moves) {
      for (const [key, ops] of Object.entries(move.groups)) {
        const type = model.types[key];
        const cases = move.cases.filter(c => c.results.includes(key)).map(c => c.name);
        for (const op of ops) {
          const atom = move.atoms.find(a => a.op === op);
          rows.push([role.name, role.duty, move.purpose, move.name, op, atom.effect,
            type.mechanism || "不单独计分", type.name, op === ops[0] ? type.points : "",
            type.rule, cases.join(" / "), atom.source, role.id, move.id, key]);
        }
      }
    }
    return rows;
  }

  function csv(rows) {
    const quote = cell => '"' + String(cell).replaceAll('"', '""') + '"';
    return rows.map(row => row.map(quote).join(",")).join("\r\n") + "\r\n";
  }

  return { profile, score, peak, adjust, breakdown, percent, factors, table, atomTable, csv };
})();

if (typeof module !== "undefined") module.exports = Budget;
