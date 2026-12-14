// イベント用ランキングの関数を、エミュレータで順番に試すスクリプト
// 使い方：
//   1. cd functions && npm run serve（functions・database・auth・hosting のエミュレータ）
//   2. リポジトリルートで node tools/ev-test.js
// 本番には接続しない（すべて 127.0.0.1 のエミュレータに送る）。

const PROJECT = "necotapufb";
const FN_BASE = `http://127.0.0.1:5001/${PROJECT}/asia-northeast1`;
const DB_BASE = "http://127.0.0.1:9000";
const DB_NS = "necotapufb-default-rtdb";
const AUTH_BASE = "http://127.0.0.1:9099/identitytoolkit.googleapis.com/v1";

let failCount = 0;

function check(label, cond, detail) {
  if (cond) {
    console.log(`  OK   ${label}`);
  } else {
    failCount++;
    console.log(`  NG   ${label}`, detail !== undefined ? JSON.stringify(detail) : "");
  }
}

// callable 関数を呼ぶ（返り値は result。エラーは { error } で返す）
async function call(name, data, idToken) {
  const headers = { "Content-Type": "application/json" };
  if (idToken) headers.Authorization = `Bearer ${idToken}`;
  const res = await fetch(`${FN_BASE}/${name}`, { method: "POST", headers, body: JSON.stringify({ data }) });
  const json = await res.json();
  return json.error ? { error: json.error } : json.result;
}

// RTDB エミュレータに管理者権限で読み書きする
async function db(method, path, body) {
  const res = await fetch(`${DB_BASE}/${path}.json?ns=${DB_NS}`, {
    method,
    headers: { Authorization: "Bearer owner", "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  return res.json();
}

async function signUp(email) {
  const res = await fetch(`${AUTH_BASE}/accounts:signUp?key=fake-key`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ email, password: "password123", returnSecureToken: true }),
  });
  return res.json();
}

function uuid() {
  return crypto.randomUUID();
}

const EQUIP = "3,5,0,0,203,0,0,0";

async function main() {
  console.log("準備：主催者と、主催者でない人を作る");
  const adminUser = await signUp(`admin${Date.now()}@example.com`);
  const otherUser = await signUp(`other${Date.now()}@example.com`);
  await db("PUT", `cfg/evAdmins/${adminUser.localId}`, true);
  const A = adminUser.idToken;

  console.log("evAdmin：権限");
  let r = await call("evAdmin", { op: "create", name: "テスト" });
  check("ログインなしは断る", r.error && r.error.status === "UNAUTHENTICATED", r);
  r = await call("evAdmin", { op: "create", name: "テスト" }, otherUser.idToken);
  check("主催者でない人は断る", r.error && r.error.status === "PERMISSION_DENIED", r);

  r = await call("evAdmin", { op: "create", name: "奈良教育DXイベント" }, A);
  check("イベントを作る", r.ok && /^[a-z0-9]{8}$/.test(r.id), r);
  const id = r.id;
  const evl = await db("GET", `evl/${id}`);
  check("イベントの一覧に入る", evl && evl.name === "奈良教育DXイベント", evl);

  console.log("端末の登録");
  r = await call("evJoin", { id });
  check("登録受付が OFF なら断る", r.ok === false && r.code === "nojoin", r);
  r = await call("evJoin", { id: "nosuchev" });
  check("無いイベントは断る", r.ok === false && r.code === "noevent", r);
  await call("evAdmin", { op: "setJoin", id, on: true }, A);
  const join = await call("evJoin", { id });
  check("登録待ちを作る", join.ok && /^\d{4}$/.test(join.pin) && join.pairId.length === 20, join);
  r = await call("evJoinStatus", { id, pairId: join.pairId });
  check("承認前は wait", r.ok && r.state === "wait", r);
  r = await call("evAdmin", { op: "approve", id, pin: join.pin === "0000" ? "0001" : "0000", label: "x" }, A);
  check("違う番号は承認できない", r.ok === false && r.code === "nopin", r);
  r = await call("evAdmin", { op: "approve", id, pin: join.pin, label: "1ばん" }, A);
  check("番号で承認する", r.ok && r.tid, r);
  const st = await call("evJoinStatus", { id, pairId: join.pairId });
  check("通行証を受け取る", st.ok && st.state === "ok" && st.tok && st.tid && st.label === "1ばん", st);
  r = await call("evJoinStatus", { id, pairId: join.pairId });
  check("通行証は 1 回だけ", r.ok && r.state === "gone", r);
  const term = await db("GET", `ev/${id}/term/${st.tid}`);
  check("サーバーにはハッシュだけ", term && term.hash && term.hash !== st.tok && !JSON.stringify(term).includes(st.tok), term);
  const pass = { id, tid: st.tid, tok: st.tok };

  // 2 台目（連続送信の制限に引っかからないように使う）
  const join2 = await call("evJoin", { id });
  await call("evAdmin", { op: "approve", id, pin: join2.pin, label: "2ばん" }, A);
  const st2 = await call("evJoinStatus", { id, pairId: join2.pairId });
  const pass2 = { id, tid: st2.tid, tok: st2.tok };

  console.log("登録待ちの上限と全部消す");
  for (let i = 0; i < 20; i++) await call("evJoin", { id });
  r = await call("evJoin", { id });
  check("20 件で full", r.ok === false && r.code === "full", r);
  await call("evAdmin", { op: "clearPend", id }, A);
  r = await call("evJoin", { id });
  check("全部消すと、また登録できる", r.ok === true, r);
  await call("evAdmin", { op: "clearPend", id }, A);

  console.log("evInfo");
  r = await call("evInfo", { id, tid: st.tid, tok: "x".repeat(43) });
  check("通行証が違えば断る", r.ok === false && r.code === "pass", r);
  r = await call("evInfo", { id });
  check("通行証なしは断る", r.ok === false && r.code === "pass", r);
  r = await call("evInfo", pass);
  check("受付前は closed、ゴーストなし", r.ok && r.state === "closed" && r.ghosts.s.top === null, r);

  console.log("受付時間");
  r = await call("evSubmit", { ...pass, div: "s", rid: uuid(), k: 100, e: EQUIP });
  check("受付前は送れない", r.ok === false && r.code === "closed", r);
  r = await call("evAdmin", { op: "open", id, closeAt: Date.now() - 1000 }, A);
  check("過去の終了予定時刻は断る", r.ok === false && r.code === "bad", r);
  r = await call("evAdmin", { op: "open", id, closeAt: Date.now() + 3600000 }, A);
  check("受付を開始する", r.ok, r);

  console.log("evSubmit：値の確認");
  const bad = [
    { div: "x", k: 100, e: EQUIP },
    { div: "s", k: 2001, e: EQUIP },
    { div: "s", k: -1, e: EQUIP },
    { div: "s", k: 100.5, e: EQUIP },
    { div: "s", k: 100, e: "1,2,3" },
    { div: "s", k: 100, e: "a,b,c,d,e,f,g,h" },
  ];
  for (const b of bad) {
    r = await call("evSubmit", { ...pass, rid: uuid(), ...b });
    check(`値の範囲外を断る ${JSON.stringify(b)}`, r.ok === false && r.code === "bad", r);
  }
  r = await call("evSubmit", { ...pass, div: "s", rid: "not-a-uuid", k: 100, e: EQUIP });
  check("記録 ID の形が違えば断る", r.ok === false && r.code === "bad", r);

  console.log("evSubmit：順位");
  // 先に 10 件の記録を直接入れておく（Kpm 200〜110）
  const t0 = Date.now() - 600000;
  for (let i = 0; i < 10; i++) {
    const k = 200 - i * 10;
    const t = t0 + i * 1000;
    await db("PUT", `ev/${id}/e/s/${uuid()}`, { k, e: EQUIP, n: "", d: 20261106, t, m: "seedseedseed", s: k * 1e10 + (1e10 - Math.floor(t / 1000)) });
  }
  const rid1 = uuid();
  r = await call("evSubmit", { ...pass, div: "s", rid: rid1, k: 105, e: EQUIP });
  check("10 位に入らない：あと 6", r.ok && r.top10 === false && r.gap === 6, r);
  r = await call("evSubmit", { ...pass, div: "s", rid: uuid(), k: 300, e: EQUIP });
  check("15 秒以内は wait", r.ok === false && r.code === "wait" && r.waitMs > 0, r);
  r = await call("evSubmit", { ...pass, div: "s", rid: rid1, k: 105, e: EQUIP });
  check("同じ記録 ID の送り直しは同じ返事（wait にならない）", r.ok && r.top10 === false && r.gap === 6, r);
  const rid2 = uuid();
  r = await call("evSubmit", { ...pass2, div: "s", rid: rid2, k: 160, e: EQUIP });
  check("同じ Kpm なら先の記録が上：6 位", r.ok && r.top10 && r.rank === 6, r);
  r = await call("evSubmit", { ...pass, div: "s", rid: rid2, k: 160, e: EQUIP });
  check("ほかの端末の記録 ID は断る", r.ok === false && r.code === "bad", r);
  const count = Object.keys(await db("GET", `ev/${id}/e/s`)).length;
  check("記録は 2 重にならない（12 件）", count === 12, count);
  const saved = await db("GET", `ev/${id}/e/s/${rid2}`);
  check("日付と時刻はサーバーで付ける", saved.d >= 20261106 && Math.abs(saved.t - Date.now()) < 60000 && saved.m === pass2.tid, saved);

  console.log("evName");
  r = await call("evName", { ...pass2, div: "s", rid: rid2, n: "ねこ" });
  check("10 位以内なら名前を付けられる", r.ok, r);
  r = await call("evName", { ...pass2, div: "s", rid: rid2, n: "ななしのねこた" });
  check("7 文字は断る", r.ok === false && r.code === "bad", r);
  r = await call("evName", { ...pass2, div: "s", rid: rid2, n: "neko" });
  check("ひらがな以外は断る", r.ok === false && r.code === "bad", r);
  r = await call("evName", { ...pass, div: "s", rid: rid2, n: "いたずら" });
  check("ほかの端末の記録には付けられない", r.ok === false && r.code === "bad", r);
  r = await call("evName", { ...pass, div: "s", rid: rid1, n: "したい" });
  check("10 位に入っていない記録は断る", r.ok === false && r.code === "notop", r);
  console.log("evName：学校（c）");
  const recS = () => db("GET", `ev/${id}/e/s/${rid2}`);
  r = await call("evName", { ...pass2, div: "s", rid: rid2, n: "ねこ", c: "B129210000016" });
  check("小学生の部：正しい code を保存する", r.ok && (await recS()).c === "B129210000016", r);
  r = await call("evName", { ...pass2, div: "s", rid: rid2, n: "ねこ", c: "OTHER" });
  check("OTHER を保存する", r.ok && (await recS()).c === "OTHER", r);
  r = await call("evName", { ...pass2, div: "s", rid: rid2, n: "ねこ", c: "" });
  check("空なら所属なし（c を持たない）", r.ok && (await recS()).c === undefined, await recS());
  await call("evName", { ...pass2, div: "s", rid: rid2, n: "ねこ", c: "OTHER" });
  r = await call("evName", { ...pass2, div: "s", rid: rid2, n: "ねこ" });
  check("c を付けずに送ると c は消える", r.ok && (await recS()).c === undefined, await recS());
  await call("evName", { ...pass2, div: "s", rid: rid2, n: "ねこ", c: "B129210000016" });
  for (const bad of ["b129210000016", "B12921000001", "B1292100000160", "other", "OTHERS", "X", 123, {}, "B129210000016 "]) {
    r = await call("evName", { ...pass2, div: "s", rid: rid2, n: "ねこ", c: bad });
    check(`形式違いの c を断る ${JSON.stringify(bad)}`, r.ok === false && r.code === "bad", r);
  }
  check("断ったあとも、前の c は変わらない", (await recS()).c === "B129210000016", await recS());
  const oldRid = uuid();
  const oldT = Date.now() - 11 * 60000;
  await db("PUT", `ev/${id}/e/h/${oldRid}`, { k: 50, e: EQUIP, n: "", d: 20261106, t: oldT, m: pass.tid, s: 50 * 1e10 + (1e10 - Math.floor(oldT / 1000)) });
  r = await call("evName", { ...pass, div: "h", rid: oldRid, n: "おそい" });
  check("作って 10 分を過ぎたら断る", r.ok === false && r.code === "late", r);

  console.log("evInfo：ゴースト");
  r = await call("evInfo", pass);
  check("1 位は 200、10 位は 120", r.ok && r.state === "open" && r.ghosts.s.top.k === 200 && r.ghosts.s.tenth.k === 120 && r.ghosts.s.top.e === EQUIP, r);
  check("記録が 1 件なら 10 位の代わりに最下位", r.ghosts.h.top.k === 50 && r.ghosts.h.tenth.k === 50, r.ghosts.h);

  console.log("部門 4 つ・合計・目標");
  const resetGap = async () => { await db("PATCH", `ev/${id}/term/${pass.tid}`, { last: 0 }); };
  const getTot = async () => (await call("evInfo", pass)).tot;
  check("4 部門のゴースト欄がある", ["s", "h", "a", "o"].every(d => r.ghosts && r.ghosts[d] && r.ghosts[d].count !== undefined), r.ghosts);
  r = await call("evInfo", pass);
  check("目標の初期値が返る", JSON.stringify(r.goals) === "[10000,50000,100000]", r.goals);
  const tot0 = r.tot;
  check("合計は数値", typeof tot0 === "number", tot0);
  await resetGap();
  const ridA = uuid();
  r = await call("evSubmit", { ...pass, div: "a", rid: ridA, k: 77, e: EQUIP });
  check("大人の部門に送れる", r.ok, r);
  r = await call("evName", { ...pass, div: "a", rid: ridA, n: "おとな", c: "B129210000016" });
  check("大人の部門は c が来ても保存しない", r.ok && (await db("GET", `ev/${id}/e/a/${ridA}`)).c === undefined && (await db("GET", `ev/${id}/e/a/${ridA}/n`)) === "おとな", r);
  check("合計に足される", (await getTot()) === tot0 + 77, await getTot());
  r = await call("evSubmit", { ...pass, div: "a", rid: ridA, k: 77, e: EQUIP });
  check("送り直しでは合計が増えない", r.ok && (await getTot()) === tot0 + 77, await getTot());
  await resetGap();
  r = await call("evSubmit", { ...pass, div: "o", rid: uuid(), k: 33, e: EQUIP });
  check("シニアの部門に送れて合計に足される", r.ok && (await getTot()) === tot0 + 110, await getTot());
  await resetGap();
  r = await call("evSubmit", { ...pass, div: "j", rid: uuid(), k: 50, e: EQUIP });
  check("旧部門 j は断る", r.ok === false && r.code === "bad", r);
  r = await call("evAdmin", { op: "setGoals", id, goals: [100, 300, 5000] }, A);
  check("setGoals", r.ok && JSON.stringify((await call("evInfo", pass)).goals) === "[100,300,5000]", r);
  for (const g of [[], [5, 3], [0, 5], [1.5], [1, 2, 3, 4, 5, 6], [10000001], "x"]) {
    r = await call("evAdmin", { op: "setGoals", id, goals: g }, A);
    check(`setGoals の不正を断る ${JSON.stringify(g)}`, r.ok === false && r.code === "bad", r);
  }
  r = await call("evAdmin", { op: "setTot", id, tot: 9990 }, A);
  check("setTot", r.ok && (await getTot()) === 9990, r);
  for (const t of [-1, 1.5, "5"]) {
    r = await call("evAdmin", { op: "setTot", id, tot: t }, A);
    check(`setTot の不正を断る ${JSON.stringify(t)}`, r.ok === false && r.code === "bad", r);
  }
  r = await call("evAdmin", { op: "setTot", id, tot: 5 }, otherUser.idToken);
  check("主催者でない人は setTot できない", r.error && r.error.status === "PERMISSION_DENIED", r);
  await call("evAdmin", { op: "delRec", id, div: "a", rid: ridA }, A);
  check("記録を消しても合計は減らない", (await getTot()) === 9990, await getTot());

  console.log("受付終了と猶予");
  await call("evAdmin", { op: "close", id }, A);
  await new Promise(res => setTimeout(res, 15500));
  r = await call("evSubmit", { ...pass, div: "h", rid: uuid(), k: 90, e: EQUIP });
  check("受付終了後 15 分は late:true で受け付ける", r.ok && r.late === true, r);
  check("late の記録も合計に足される", (await getTot()) === 9990 + 90, await getTot());
  const lateRecs = Object.values(await db("GET", `ev/${id}/e/h`)).filter(x => x.late);
  check("記録に late:true が付く", lateRecs.length === 1, lateRecs);
  await db("PATCH", `ev/${id}/info`, { closedAt: Date.now() - 16 * 60000 });
  r = await call("evSubmit", { ...pass2, div: "h", rid: uuid(), k: 90, e: EQUIP });
  check("猶予を過ぎたら closed", r.ok === false && r.code === "closed", r);
  r = await call("evAdmin", { op: "open", id, closeAt: Date.now() + 3600000 }, A);
  await db("PATCH", `ev/${id}/info`, { closeAt: Date.now() - 1000 });
  r = await call("evInfo", pass);
  check("終了予定時刻を過ぎたら自動で受け付けない（猶予中は late）", r.ok && r.state === "late", r);

  console.log("管理：名前・記録・端末の取り消し");
  r = await call("evAdmin", { op: "delName", id, div: "s", rid: rid2 }, A);
  check("名前を消す", r.ok && (await db("GET", `ev/${id}/e/s/${rid2}/n`)) === "", r);
  check("名前を消すと学校も消える", (await db("GET", `ev/${id}/e/s/${rid2}/c`)) === null, await db("GET", `ev/${id}/e/s/${rid2}`));
  r = await call("evAdmin", { op: "delRec", id, div: "s", rid: rid1 }, A);
  check("記録を消す", r.ok && (await db("GET", `ev/${id}/e/s/${rid1}`)) === null, r);
  r = await call("evAdmin", { op: "revoke", id, tid: pass2.tid }, A);
  r = await call("evInfo", pass2);
  check("取り消した端末は断る", r.ok === false && r.code === "pass", r);

  console.log("イベント終了");
  r = await call("evAdmin", { op: "end", id }, A);
  check("イベントを終了する", r.ok, r);
  r = await call("evSubmit", { ...pass, div: "s", rid: uuid(), k: 100, e: EQUIP });
  check("終了後は送れない", r.ok === false, r);
  r = await call("evInfo", pass);
  check("終了後は通行証が無効", r.ok === false && r.code === "pass", r);
  r = await call("evJoin", { id });
  check("終了後は登録できない", r.ok === false && r.code === "noevent", r);
  const left = await db("GET", `ev/${id}/e/s`);
  check("記録は残る", left && Object.keys(left).length === 11, left && Object.keys(left).length);

  console.log("RTDB のルール（クライアントから）");
  const pub = await fetch(`${DB_BASE}/ev/${id}.json?ns=${DB_NS}`);
  check("ログインなしは読めない", pub.status === 401, pub.status);
  const asOther = await fetch(`${DB_BASE}/ev/${id}.json?ns=${DB_NS}&auth=${otherUser.idToken}`);
  check("主催者でない人は読めない", asOther.status === 401, asOther.status);
  const asAdmin = await fetch(`${DB_BASE}/ev/${id}/info.json?ns=${DB_NS}&auth=${A}`);
  check("主催者は読める", asAdmin.status === 200, asAdmin.status);
  const w = await fetch(`${DB_BASE}/ev/${id}/info/open.json?ns=${DB_NS}&auth=${A}`, { method: "PUT", body: "true" });
  check("主催者でも直接は書けない", w.status === 401, w.status);

  console.log(failCount === 0 ? "\nすべて OK" : `\nNG が ${failCount} 件あります`);
  process.exit(failCount === 0 ? 0 : 1);
}

main().catch(e => {
  console.error(e);
  process.exit(1);
});
