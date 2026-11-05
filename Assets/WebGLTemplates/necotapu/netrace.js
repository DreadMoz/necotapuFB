// ============================================================
// ネット対戦（B）の通信（Firebase Realtime Database）
// - index.html の raceConnectFromUnity から、対戦モードに入ったときだけ読み込まれる。
// - Unity からは window.race*FromUnity を呼び、結果は SendMessage('OnlineRace', ...) で返す。
// - データの形とルールは 調査_対戦通信.md（対戦）・調査_レース.md（レース）と database.rules.json を参照。
// - テンプレート（Assets/WebGLTemplates/necotapu/）と WebGL/ の 2 か所に同じものを置く。
// ============================================================
import {
    getDatabase, ref, child, get, set, update, remove, onValue, onChildAdded, onChildChanged, onChildRemoved,
    onDisconnect, serverTimestamp, goOnline, goOffline
} from "https://www.gstatic.com/firebasejs/10.7.1/firebase-database.js";

// Realtime Database の URL（公開値。Unity の FirebaseConfig の databaseUrl は古いため使わない）
const DB_URL = "https://necotapufb-default-rtdb.asia-southeast1.firebasedatabase.app";
const UNITY_OBJECT = "OnlineRace";      // 結果を受け取る Unity の GameObject 名
const MAX_SEATS = 3;                    // 対戦の席の数（ルールの ^[1-3]$ と合わせる）
const START_DELAY_MS = 5000;            // スタートを押してから開始するまでの時間（ルールは 1〜15 秒）
const PROGRESS_MIN_INTERVAL_MS = 4500;  // 進み具合を送る最短の間隔（ルールは 4 秒）
const CONNECT_TIMEOUT_MS = 15000;       // 接続を待つ時間
const CREATE_INTERVAL_MS = 60000;       // 1 人がへやを作れる間隔（ルールと合わせる）
const DAY_MS = 86400000;
const JST_OFFSET_MS = 9 * 3600000;

// レース（②）。データの形とルールは 調査_レース.md と database.rules.json を参照
const RACE_KIND = "r";                  // へやの種類（y）。無ければ対戦
const RACE_MAX = 40;                    // 走れる子どもの数（主催者は数えない）
const RACE_MAX_NO = 200;                // 許可の番号の上限（ルールと合わせる）
const RACE_MAX_ROUNDS = 10;             // 1 つのへやで走れる回数（ルールと合わせる）
const RACE_START_DELAY_MS = 10000;      // スタートを押してから開始するまで（結果画面から戻る時間を含む）
const RACE_BUSY_MS = 65000;             // 開始時刻からこの時間は「走っている間」（ルールと合わせる）
const RACE_RANK_WAIT_MS = 8000;         // 時間切れのあと、結果を待って順位を書くまでの最長

let db = null;
let serverOffset = 0;           // サーバー時刻 − 端末の時刻（ミリ秒）
let offsetUnsub = null;
let room = null;                // 今いるへやの状態（いなければ null）

// ------------------------------------------------------------
// 共通
// ------------------------------------------------------------
function log(msg) {
    console.log(`[netrace ${new Date().toLocaleTimeString()}] ${msg}`);
}

function sendToUnity(method, arg) {
    const text = (typeof arg === "string") ? arg : JSON.stringify(arg);
    log(`→ Unity ${method}(${text})`);
    if (window.unityInstance) {
        window.unityInstance.SendMessage(UNITY_OBJECT, method, text);
    }
}

function serverNow() {
    return Date.now() + serverOffset;
}

function isDenied(e) {
    return e && /permission/i.test(String(e.code || e.message));
}

/** ログイン中のユーザーを返す。ゲスト（匿名）やメールのないユーザーは null。 */
function currentMember() {
    const user = window.auth && window.auth.currentUser;
    if (!user || user.isAnonymous || !user.email) return null;
    const domain = user.email.split("@")[1].toLowerCase();
    return { uid: user.uid, domain, prefix: domain.replace(/\./g, "_").slice(0, 3) };
}

/** あいことばを大文字にそろえて確かめる。正しくなければ null。 */
function normalizeCode(code) {
    const c = String(code || "").trim().toUpperCase();
    return /^[A-Z0-9]{4}$/.test(c) ? c : null;
}

function roomPath(member, code) {
    return `r/${member.prefix}/${code}`;
}

/** 二重タブの確かめ用の印（ルールは英小文字と数字 4〜16 文字）。 */
function randomId() {
    const v = crypto.getRandomValues(new Uint32Array(2));
    return v[0].toString(36).padStart(7, "0") + v[1].toString(36).padStart(7, "0");
}

/** レースの回が走っている間（開始前のカウントダウンを含む）か。 */
function raceBusy(s) {
    return !!s && serverNow() <= s.at + RACE_BUSY_MS + 1000;
}

// ------------------------------------------------------------
// 接続
// ------------------------------------------------------------
/** DB に接続する（index.html の raceConnectFromUnity から呼ばれる）。 */
export function connect() {
    if (!currentMember()) {
        sendToUnity("OnRaceError", "guest");
        return;
    }
    if (!db) db = getDatabase(window.app, DB_URL);
    goOnline(db);
    if (!offsetUnsub) {
        offsetUnsub = onValue(ref(db, ".info/serverTimeOffset"), (snap) => {
            serverOffset = snap.val() || 0;
        });
    }
    let done = false;
    const timer = setTimeout(() => {
        if (done) return;
        done = true;
        unsub();
        sendToUnity("OnRaceError", "offline");
    }, CONNECT_TIMEOUT_MS);
    const unsub = onValue(ref(db, ".info/connected"), (snap) => {
        if (done || snap.val() !== true) return;
        done = true;
        clearTimeout(timer);
        // onValue のコールバック内で解除するため、次の処理に回す
        setTimeout(() => unsub(), 0);
        log("接続しました");
        sendToUnity("OnRaceReady", "");
    });
}

// ------------------------------------------------------------
// へやを作る
// ------------------------------------------------------------
async function createRoom(code, odai, equip, kpm, kind) {
    const member = currentMember();
    if (!member || !db) { sendToUnity("OnRaceError", member ? "offline" : "guest"); return; }
    const c = normalizeCode(code);
    if (!c) { sendToUnity("OnRaceError", "badcode"); return; }
    if (room) await leaveRoom(false);
    goOnline(db);   // 一度 raceLeaveFromUnity で切ったあとでも使えるようにする

    try {
        // 1 人 1 分に 1 回まで
        const last = (await get(ref(db, `u/${member.uid}`))).val();
        if (last && serverNow() - last < CREATE_INTERVAL_MS) { sendToUnity("OnRaceError", "wait"); return; }

        // レースのへやは作成では数えない（最初のスタートで数える：startRaceRound）
        if (kind === RACE_KIND) { await createRaceRoom(member, c, String(odai)); return; }

        const limit = (await get(ref(db, "cfg/roomsPerDay"))).val();
        const path = roomPath(member, c);
        for (let attempt = 0; attempt < 3; attempt++) {
            // 1 日の上限カウンター（日本時間の日付番号ごと）
            const cnt = (await get(ref(db, "cnt"))).val();
            const today = Math.floor((serverNow() + JST_OFFSET_MS) / DAY_MS);
            const n = (cnt && cnt.day === today) ? cnt.n + 1 : 1;
            if (typeof limit !== "number" || n > limit) { sendToUnity("OnRaceError", "limit"); return; }

            // へや作成・カウンター +1・作成時刻を 1 回の書き込みで行う（重複や上限はルールで判定）
            const updates = {};
            updates[path] = {
                d: member.domain,
                h: member.uid,
                t: serverTimestamp(),
                o: String(odai),
                m: { 1: member.uid },
                p: { 1: { e: String(equip), k: Number(kpm) || 0 } }
            };
            updates["cnt"] = { day: today, n };
            updates[`u/${member.uid}`] = serverTimestamp();
            try {
                await update(ref(db), updates);
            } catch (e) {
                if (!isDenied(e)) throw e;
                // ほかの人が同時にカウンターを増やしたときはやり直す。そうでなければ使用中とみなす
                const now = (await get(ref(db, "cnt"))).val();
                if (JSON.stringify(now) !== JSON.stringify(cnt)) continue;
                sendToUnity("OnRaceError", "used");
                return;
            }
            room = newRoomState(member, c, 1, true, String(odai));
            // スタート前に主催者が抜けたら、へやを消す
            await onDisconnect(ref(db, path)).remove();
            watchRoom();
            sendToUnity("OnRaceCreated", { code: c, seat: 1, odai: String(odai) });
            return;
        }
        sendToUnity("OnRaceError", "busy");
    } catch (e) {
        log("へやの作成に失敗しました: " + e.message);
        sendToUnity("OnRaceError", isDenied(e) ? "denied" : "offline");
    }
}

// ------------------------------------------------------------
// へやに入る
// ------------------------------------------------------------
async function joinRoom(code, equip, kpm) {
    const member = currentMember();
    if (!member || !db) { sendToUnity("OnRaceError", member ? "offline" : "guest"); return; }
    const c = normalizeCode(code);
    if (!c) { sendToUnity("OnRaceError", "badcode"); return; }
    if (room) await leaveRoom(false);
    goOnline(db);   // 一度 raceLeaveFromUnity で切ったあとでも使えるようにする

    const path = roomPath(member, c);
    try {
        // へやの種類だけを先に読む（レースのへやは全体を読まない）
        let kind;
        try {
            kind = (await get(ref(db, `${path}/y`))).val();
        } catch (e) {
            if (isDenied(e)) { sendToUnity("OnRaceError", "notfound"); return; }
            throw e;
        }
        if (kind === RACE_KIND) { await joinRaceRoom(member, c, path, equip, kpm); return; }

        for (let attempt = 0; attempt < 3; attempt++) {
            let val;
            try {
                val = (await get(ref(db, path))).val();
            } catch (e) {
                // ないへや・ほかのドメインのへやはルールで読めない
                if (isDenied(e)) { sendToUnity("OnRaceError", "notfound"); return; }
                throw e;
            }
            if (!val) { sendToUnity("OnRaceError", "notfound"); return; }
            if (val.s) { sendToUnity("OnRaceError", "started"); return; }

            const seats = val.m || {};
            let seat = 0;
            let rejoin = false;
            for (let i = 1; i <= MAX_SEATS; i++) {
                if (seats[i] === member.uid) { seat = i; rejoin = true; break; }
            }
            if (!seat) {
                for (let i = 1; i <= MAX_SEATS; i++) {
                    if (!seats[i]) { seat = i; break; }
                }
            }
            if (!seat) { sendToUnity("OnRaceError", "full"); return; }

            // 席・装備（戻るときは切れた印も消す）を 1 回の書き込みで行う
            const updates = {};
            if (!rejoin) updates[`${path}/m/${seat}`] = member.uid;
            updates[`${path}/p/${seat}`] = { e: String(equip), k: Number(kpm) || 0 };
            if (rejoin) updates[`${path}/x/${seat}`] = null;
            try {
                await update(ref(db), updates);
            } catch (e) {
                // 席の取り合いに負けた・その間にスタートした、などは読み直してやり直す
                if (isDenied(e)) continue;
                throw e;
            }
            const isHost = (val.h === member.uid);
            room = newRoomState(member, c, seat, isHost, val.o);
            if (isHost) {
                await onDisconnect(ref(db, path)).remove();
            } else {
                await onDisconnect(ref(db, `${path}/x/${seat}`)).set(true);
            }
            watchRoom();
            sendToUnity("OnRaceJoined", { code: c, seat, odai: val.o, host: isHost, rejoin });
            return;
        }
        sendToUnity("OnRaceError", "busy");
    } catch (e) {
        log("へやに入れませんでした: " + e.message);
        sendToUnity("OnRaceError", isDenied(e) ? "denied" : "offline");
    }
}

function newRoomState(member, code, seat, isHost, odai) {
    return {
        path: roomPath(member, code),
        code, seat, isHost, odai,
        profiles: {},       // 席 → { e, k }
        gone: {},           // 席 → true（切れた）
        start: null,        // { sd, k, at }
        lastProgressAt: 0,
        lastCount: 0,
        finalSent: false,
        unsubs: []
    };
}

// ------------------------------------------------------------
// へやの変化を受け取る（変化した子だけが届くように、子ごとに聞く）
// ------------------------------------------------------------
function watchRoom() {
    const r = room;
    const base = ref(db, r.path);
    const mine = (key) => Number(key) === r.seat;
    const on = (fn) => r.unsubs.push(fn);
    const closed = (reason) => {
        if (room !== r) return;
        sendToUnity("OnRaceClosed", reason);
        stopWatching(r);
        room = null;
    };

    // 主催者のID が消えたら、へやが消えた
    on(onValue(child(base, "h"), (snap) => {
        if (snap.val() === null) closed("host");
    }, () => closed("host")));

    const onSeat = (snap) => {
        const v = snap.val() || {};
        r.profiles[snap.key] = v;
        if (!mine(snap.key)) sendToUnity("OnRaceSeat", { seat: Number(snap.key), e: v.e, k: v.k });
    };
    on(onChildAdded(child(base, "p"), onSeat));
    on(onChildChanged(child(base, "p"), onSeat));

    on(onValue(child(base, "s"), (snap) => {
        const s = snap.val();
        if (!s || r.start) return;
        r.start = s;
        sendToUnity("OnRaceStart", { seed: s.sd, k: s.k, startInMs: Math.round(s.at - serverNow()) });
    }));

    const onProgress = (snap) => {
        if (mine(snap.key)) return;
        sendToUnity("OnRaceProgress", { seat: Number(snap.key), c: (snap.val() || {}).c || 0 });
    };
    on(onChildAdded(child(base, "c"), onProgress));
    on(onChildChanged(child(base, "c"), onProgress));

    on(onChildAdded(child(base, "f"), (snap) => {
        if (mine(snap.key)) return;
        const v = snap.val() || {};
        sendToUnity("OnRaceFinal", { seat: Number(snap.key), c: v.c || 0, x: v.x || 0 });
    }));

    on(onChildAdded(child(base, "x"), (snap) => {
        r.gone[snap.key] = true;
        if (!mine(snap.key)) sendToUnity("OnRaceDisconnected", { seat: Number(snap.key) });
    }));
    on(onChildRemoved(child(base, "x"), (snap) => {
        delete r.gone[snap.key];
        if (!mine(snap.key)) sendToUnity("OnRaceReconnected", { seat: Number(snap.key) });
    }));
}

function stopWatching(r) {
    r.unsubs.forEach((fn) => { try { fn(); } catch (_) {} });
    r.unsubs = [];
    if (r.rankTimer) { clearTimeout(r.rankTimer); r.rankTimer = null; }
    if (r.markTimer) { clearTimeout(r.markTimer); r.markTimer = null; }
}

// ------------------------------------------------------------
// スタート（主催者だけ）
// ------------------------------------------------------------
async function startRace() {
    const r = room;
    if (!r || !r.isHost) { sendToUnity("OnRaceError", "nothost"); return; }
    if (r.kind === RACE_KIND) { await startRaceRound(r); return; }
    if (r.start) return;

    const active = Object.keys(r.profiles).filter((s) => !r.gone[s]);
    if (active.length < 2) { sendToUnity("OnRaceError", "notenough"); return; }

    // コースの長さは、参加者の中で一番速い Kpm で決める（各端末が TypingCourse で計算する）
    const k = Math.max(...active.map((s) => Number(r.profiles[s].k) || 0));
    const sd = crypto.getRandomValues(new Uint32Array(1))[0] & 0x7fffffff;
    const at = Math.round(serverNow() + START_DELAY_MS);
    try {
        await set(ref(db, `${r.path}/s`), { sd, k, at });
        // スタート後は、主催者が切れてもへやを消さず、切れた印だけ付ける
        await onDisconnect(ref(db, r.path)).cancel();
        await onDisconnect(ref(db, `${r.path}/x/${r.seat}`)).set(true);
    } catch (e) {
        log("スタートできませんでした: " + e.message);
        sendToUnity("OnRaceError", isDenied(e) ? "denied" : "offline");
    }
}

// ------------------------------------------------------------
// 進み具合・結果
// ------------------------------------------------------------
function sendProgress(count) {
    const r = room;
    if (!r || !r.start || r.finalSent) return;
    if (r.kind === RACE_KIND && (r.isHost || !r.admitted)) return;
    const now = Date.now();
    if (now - r.lastProgressAt < PROGRESS_MIN_INTERVAL_MS) return;
    r.lastProgressAt = now;
    r.lastCount = Math.max(r.lastCount, Math.floor(Number(count) || 0));
    const target = (r.kind === RACE_KIND)
        ? set(ref(db, `${r.path}/rc/${r.uid}`), { n: r.round, c: r.lastCount, t: serverTimestamp() })
        : set(ref(db, `${r.path}/c/${r.seat}`), { c: r.lastCount, t: serverTimestamp() });
    target
        .catch((e) => log("進み具合を送れませんでした: " + e.message));
}

function sendFinal(count, miss) {
    const r = room;
    if (!r || !r.start || r.finalSent) return;
    if (r.kind === RACE_KIND && (r.isHost || !r.admitted)) return;
    r.finalSent = true;
    const c = Math.max(r.lastCount, Math.floor(Number(count) || 0));
    const x = Math.floor(Number(miss) || 0);
    const target = (r.kind === RACE_KIND)
        ? set(ref(db, `${r.path}/rf/${r.uid}`), { n: r.round, c, x })
        : set(ref(db, `${r.path}/f/${r.seat}`), { c, x });
    target
        .catch((e) => log("結果を送れませんでした: " + e.message));
}

// ------------------------------------------------------------
// レース（②）：へやを作る・入る
// - 子どもはユーザー ID ごとの場所（rj/rx/rc/rf/{uid}）にだけ書く。席の取り合いが無いので一斉に入っても busy にならない。
// - 40 匹の上限は、主催者が ra/{uid} に許可（番号）か満員（0）を書いて守る。
// - 回の番号 n を s・rc・rf・rr に持たせ、2 回目以降も数が混ざらないようにする。
// ------------------------------------------------------------
function newRaceState(member, code, isHost, odai, round) {
    return {
        kind: RACE_KIND,
        path: roomPath(member, code),
        code, seat: 0, uid: member.uid, isHost, odai,
        round,              // 今の回の番号（s.n）
        start: null,        // 今の回の { n, sd, at }
        notified: 0,        // 主催者：Unity にスタートを知らせた回
        admitted: false,    // 子ども：許可が出た
        z: null,            // 子ども：このタブの印
        hostAway: false,    // 子ども：主催者が切れている
        lastProgressAt: 0,
        lastCount: 0,
        finalSent: false,
        entrants: {},       // 主催者：uid → { a: 許可の番号, az: 許可したときの z, e, k, gone, f, rr }
        rankDue: 0,         // 主催者：この回は順位を書く時刻を過ぎた（あとから届いた結果もすぐ書く）
        roundDone: 0,       // 主催者：この回の順位をまとめて書き終えた
        rankTimer: null,
        startPending: false,    // 主催者：回の開始を書いて、サーバーの返事を待っている
        netLost: false,     // 接続が切れている（戻ったら切れた印を直す）
        markTimer: null,    // 子ども：走り終わってから切れた印を消すタイマー
        unsubs: []
    };
}

async function createRaceRoom(member, c, odai) {
    const path = roomPath(member, c);
    const updates = {};
    // 主催者は走らないので、席（m・p）は書かない
    updates[path] = { y: RACE_KIND, d: member.domain, h: member.uid, t: serverTimestamp(), o: odai };
    updates[`u/${member.uid}`] = serverTimestamp();
    try {
        await update(ref(db), updates);
    } catch (e) {
        if (isDenied(e)) { sendToUnity("OnRaceError", "used"); return; }
        throw e;
    }
    room = newRaceState(member, c, true, odai, 0);
    // 主催者が切れても、へやは消さずに印だけ付ける（同じあいことばで戻れる）
    await onDisconnect(ref(db, `${path}/hx`)).set(true);
    await watchRaceHost(room);
    sendToUnity("OnRaceCreated", { code: c, seat: 0, odai, kind: RACE_KIND });
}

async function joinRaceRoom(member, c, path, equip, kpm) {
    // へや全体は読まず、必要な場所だけを読む
    const [h, o, s] = await Promise.all(["h", "o", "s"].map((k) => get(ref(db, `${path}/${k}`)).then((snap) => snap.val())));
    if (!h) { sendToUnity("OnRaceError", "notfound"); return; }
    const round = (s && s.n) || 0;

    if (h === member.uid) {
        // 主催者が戻ってきた
        await remove(ref(db, `${path}/hx`));
        room = newRaceState(member, c, true, o, round);
        room.start = s || null;
        await onDisconnect(ref(db, `${path}/hx`)).set(true);
        await watchRaceHost(room);
        sendToUnity("OnRaceJoined", { code: c, seat: 0, odai: o, host: true, rejoin: true, kind: RACE_KIND, round });
        return;
    }

    // 走っている間は入れない（回と回の間なら、新しい子も切れた子も入れる）
    if (raceBusy(s)) { sendToUnity("OnRaceError", "started"); return; }
    const z = randomId();
    const updates = {};
    updates[`${path}/rj/${member.uid}`] = { e: String(equip), k: Number(kpm) || 0, z };
    updates[`${path}/rx/${member.uid}`] = null;
    try {
        await update(ref(db), updates);
    } catch (e) {
        if (isDenied(e)) { sendToUnity("OnRaceError", "started"); return; }   // その間にスタートした
        throw e;
    }
    room = newRaceState(member, c, false, o, round);
    room.z = z;
    await onDisconnect(ref(db, `${path}/rx/${member.uid}`)).set(true);
    watchRaceChild(room);
    // 許可（OnRaceAdmitted）は主催者が出す。主催者が切れている間は「まってね」のまま
    sendToUnity("OnRaceJoined", { code: c, seat: 0, odai: o, host: false, rejoin: false, kind: RACE_KIND, round });
}

// ------------------------------------------------------------
// レース：一瞬切れて自動でつながり直したとき
// onDisconnect は 1 回動くと消えるので、登録し直して切れた印（hx / rx）を消す。
// ------------------------------------------------------------
function watchRaceConnection(r) {
    r.unsubs.push(onValue(ref(db, ".info/connected"), (snap) => {
        if (room !== r) return;
        if (snap.val() !== true) { r.netLost = true; return; }
        if (!r.netLost) return;
        r.netLost = false;
        restoreRaceMark(r);
    }));
}

async function restoreRaceMark(r) {
    const mark = r.isHost ? `${r.path}/hx` : `${r.path}/rx/${r.uid}`;
    try {
        await onDisconnect(ref(db, mark)).set(true);
        await clearRaceMark(r, mark);
    } catch (e) {
        log("切れた印を直せませんでした: " + e.message);
    }
}

async function clearRaceMark(r, mark) {
    if (room !== r || r.netLost) return;
    // 子どもの rx は走っている間は消せない（ルール）ので、終わるのを待つ
    if (!r.isHost && raceBusy(r.start)) {
        if (r.markTimer) clearTimeout(r.markTimer);
        const wait = r.start.at + RACE_BUSY_MS + 2000 - serverNow();
        r.markTimer = setTimeout(() => {
            r.markTimer = null;
            clearRaceMark(r, mark).catch((e) => log("切れた印を消せませんでした: " + e.message));
        }, Math.max(1000, wait));
        return;
    }
    await remove(ref(db, mark));
}

function raceClosed(r, reason) {
    if (room !== r) return;
    sendToUnity("OnRaceClosed", reason);
    stopWatching(r);
    room = null;
}

// ------------------------------------------------------------
// レース：子どもが受け取る（自分の分とへやの状態だけ）
// ------------------------------------------------------------
function watchRaceChild(r) {
    const base = ref(db, r.path);
    const on = (fn) => r.unsubs.push(fn);
    watchRaceConnection(r);

    on(onValue(child(base, "h"), (snap) => {
        if (snap.val() === null) raceClosed(r, "host");
    }, () => raceClosed(r, "host")));

    on(onValue(child(base, "hx"), (snap) => {
        const away = snap.val() === true;
        if (room !== r || away === r.hostAway) return;
        r.hostAway = away;
        sendToUnity("OnRaceHostAway", { away });
    }));

    on(onValue(child(base, `ra/${r.uid}`), (snap) => {
        const v = snap.val();
        if (!v || room !== r) return;
        if (v.a >= 1) {
            // 前に許可された子が戻ったときは、主催者がいなくてもそのまま走れる
            if (r.admitted) return;
            r.admitted = true;
            sendToUnity("OnRaceAdmitted", { no: v.a });
            // スタートの知らせが許可より先に届いたとき：開始前なら、この回も走る
            const s = r.start;
            if (s && serverNow() < s.at) {
                sendToUnity("OnRaceStart", { seed: s.sd, k: 0, startInMs: Math.round(s.at - serverNow()), round: s.n });
            }
        } else if (v.z === r.z) {
            sendToUnity("OnRaceError", "full");
            leaveRoom(false);
        }
    }));

    on(onValue(child(base, `rj/${r.uid}/z`), (snap) => {
        const z = snap.val();
        if (z === null || z === r.z || room !== r) return;
        // 同じ子がほかのタブで入った。このタブだけ出る（切れた印は付けない）
        log("ほかのタブで同じ子が入ったため、このタブはへやを出ます");
        stopWatching(r);
        room = null;
        onDisconnect(ref(db, `${r.path}/rx/${r.uid}`)).cancel().catch(() => {});
        sendToUnity("OnRaceError", "other");
    }));

    on(onValue(child(base, "s"), (snap) => {
        const s = snap.val();
        if (!s || !(s.n > r.round) || room !== r) return;
        r.round = s.n;
        r.start = s;
        r.lastProgressAt = 0;
        r.lastCount = 0;
        r.finalSent = false;
        if (!r.admitted) { log(`許可が出ていないため、${s.n} 回目は走りません`); return; }
        sendToUnity("OnRaceStart", { seed: s.sd, k: 0, startInMs: Math.round(s.at - serverNow()), round: s.n });
    }));

    on(onValue(child(base, `rr/${r.uid}`), (snap) => {
        const v = snap.val();
        if (!v || v.n !== r.round || room !== r) return;
        sendToUnity("OnRaceRank", { round: v.n, rank: v.r, total: v.t });
    }));
}

// ------------------------------------------------------------
// レース：主催者（観戦画面）が受け取る（全員分）
// Unity には uid のかわりに許可の番号（id）で知らせる。
// ------------------------------------------------------------
function entrant(r, uid) {
    return r.entrants[uid] || (r.entrants[uid] = {});
}

async function watchRaceHost(r) {
    const base = ref(db, r.path);
    const on = (fn) => r.unsubs.push(fn);
    watchRaceConnection(r);

    // 戻ってきたときに許可をやり直さないよう、先に許可と切れた印を読んでおく
    const [ra, rx] = await Promise.all([get(child(base, "ra")), get(child(base, "rx"))].map((p) => p.then((snap) => snap.val() || {})));
    for (const uid of Object.keys(ra)) Object.assign(entrant(r, uid), { a: ra[uid].a, az: ra[uid].z });
    for (const uid of Object.keys(rx)) entrant(r, uid).gone = true;

    on(onValue(child(base, "h"), (snap) => {
        if (snap.val() === null) raceClosed(r, "host");
    }, () => raceClosed(r, "host")));

    const onEntry = (snap) => {
        if (room !== r) return;
        const uid = snap.key;
        const v = snap.val() || {};
        const e = entrant(r, uid);
        Object.assign(e, { e: v.e, k: v.k });
        if (e.a === undefined || (e.a === 0 && e.az !== v.z)) {
            // 新しい子（または満員だった子のやり直し）：切れていない許可済みが 40 未満なら許可する
            const entrants = Object.values(r.entrants);
            const active = entrants.filter((x) => x.a >= 1 && !x.gone).length;
            const next = Math.max(0, ...entrants.map((x) => x.a || 0)) + 1;
            e.a = (active < RACE_MAX && next <= RACE_MAX_NO) ? next : 0;
            e.az = v.z;
            set(child(base, `ra/${uid}`), { a: e.a, z: v.z })
                .catch((err) => log("許可を書けませんでした: " + err.message));
        }
        if (e.a >= 1) sendToUnity("OnRaceEntrant", { id: e.a, e: e.e, k: e.k, gone: !!e.gone });
    };
    on(onChildAdded(child(base, "rj"), onEntry));
    on(onChildChanged(child(base, "rj"), onEntry));

    on(onChildAdded(child(base, "rx"), (snap) => {
        const e = entrant(r, snap.key);
        e.gone = true;
        if (e.a >= 1) sendToUnity("OnRaceEntrantGone", { id: e.a });
    }));
    on(onChildRemoved(child(base, "rx"), (snap) => {
        const e = entrant(r, snap.key);
        e.gone = false;
        if (e.a >= 1) sendToUnity("OnRaceEntrantBack", { id: e.a });
    }));

    const onProgress = (snap) => {
        const v = snap.val() || {};
        const e = entrant(r, snap.key);
        if (v.n !== r.round || !(e.a >= 1)) return;
        sendToUnity("OnRaceEntrantProgress", { id: e.a, c: v.c || 0 });
    };
    on(onChildAdded(child(base, "rc"), onProgress));
    on(onChildChanged(child(base, "rc"), onProgress));

    const onFinal = (snap) => {
        const v = snap.val() || {};
        const e = entrant(r, snap.key);
        e.f = v;
        if (v.n !== r.round || !(e.a >= 1)) return;
        sendToUnity("OnRaceEntrantFinal", { id: e.a, c: v.c || 0, x: v.x || 0 });
        maybeRank(r);
    };
    on(onChildAdded(child(base, "rf"), onFinal));
    on(onChildChanged(child(base, "rf"), onFinal));

    const onRank = (snap) => {
        const v = snap.val() || {};
        const e = entrant(r, snap.key);
        e.rr = v;
        if (v.n !== r.round || !(e.a >= 1)) return;
        sendToUnity("OnRaceEntrantRank", { id: e.a, rank: v.r, total: v.t });
    };
    on(onChildAdded(child(base, "rr"), onRank));
    on(onChildChanged(child(base, "rr"), onRank));

    on(onValue(child(base, "s"), (snap) => {
        // 自分の書き込みはサーバーの返事より先に手元で反映されるので、返事を待つ間は受け取らない
        if (r.startPending) return;
        const s = snap.val();
        if (s) announceRaceStart(r, s);
    }));
}

// 回の開始を主催者の手元に反映し、Unity に知らせる（サーバーが受け付けた回だけ）
function announceRaceStart(r, s) {
    if (room !== r) return;
    r.round = s.n;
    r.start = s;
    if (s.n <= r.notified) return;
    r.notified = s.n;
    // 観戦画面のコースの長さは、走る子の Kpm の最大で全員共通にする（主催者は入れない）
    const ks = Object.values(r.entrants).filter((x) => x.a >= 1 && !x.gone).map((x) => Number(x.k) || 0);
    const k = ks.length ? Math.max(...ks) : 0;
    sendToUnity("OnRaceStart", { seed: s.sd, k, startInMs: Math.round(s.at - serverNow()), round: s.n });
    scheduleRank(r);
}

// 時間切れ + 待ち時間で順位を書く（戻ってきたときは、結果が届くのを少し待ってから）
function scheduleRank(r) {
    if (r.rankTimer) clearTimeout(r.rankTimer);
    const n = r.round;
    const wait = Math.max(1500, r.start.at + 60000 + RACE_RANK_WAIT_MS - serverNow());
    r.rankTimer = setTimeout(() => {
        r.rankTimer = null;
        if (room !== r || r.round !== n) return;
        r.rankDue = n;
        rankPending(r);
    }, wait);
}

// 結果が届いたとき：待ち時間を過ぎていればすぐ、そうでなければ全員分そろったら順位を書く
function maybeRank(r) {
    const n = r.round;
    if (r.rankDue === n) { rankPending(r); return; }
    const active = Object.values(r.entrants).filter((e) => e.a >= 1 && !e.gone);
    const waiting = active.some((e) => !(e.f && e.f.n === n));
    if (!waiting) {
        r.rankDue = n;
        rankPending(r);
    }
}

// 結果の届いた子のうち、まだ順位を書いていない子の順位を、1 回の update でまとめて書く。
// 文字数が多い順 → 同じならミスが少ない順 → それも同じなら同じ順位（1, 2, 2, 4）。
// あとから届いた子は、その子だけ書く（ほかの子の順位は書き直さない）。
function rankPending(r) {
    const n = r.round;
    const finals = Object.entries(r.entrants).filter(([, e]) => e.a >= 1 && e.f && e.f.n === n);
    const pending = finals.filter(([, e]) => !(e.rr && e.rr.n === n));
    const first = (r.roundDone !== n);
    if (pending.length === 0) {
        // 結果が無いときと、主催者が戻る前に全員の順位を書き終えていたとき
        if (first) {
            r.roundDone = n;
            sendToUnity("OnRaceRoundDone", { round: n, total: finals.length });
        }
        return;
    }
    const total = finals.length;
    const updates = {};
    for (const [uid, e] of pending) {
        const better = finals.filter(([, o]) => o.f.c > e.f.c || (o.f.c === e.f.c && o.f.x < e.f.x)).length;
        e.rr = { n, r: better + 1, t: total };
        updates[uid] = e.rr;
    }
    if (first) r.roundDone = n;
    update(ref(db, `${r.path}/rr`), updates)
        .then(() => {
            log(`${n} 回目の順位を ${pending.length} 件書きました`);
            if (first && room === r) sendToUnity("OnRaceRoundDone", { round: n, total });
        })
        .catch((e) => log("順位を書けませんでした: " + e.message));
}

// ------------------------------------------------------------
// レース：スタート・つぎの回（主催者だけ）
// 最初のスタートで、1 日のレースの上限カウンター（cntR）を 1 増やす。
// ------------------------------------------------------------
async function startRaceRound(r) {
    if (raceBusy(r.start)) { sendToUnity("OnRaceError", "running"); return; }
    if (r.round >= RACE_MAX_ROUNDS) { sendToUnity("OnRaceError", "maxround"); return; }
    const active = Object.values(r.entrants).filter((e) => e.a >= 1 && !e.gone);
    if (active.length < 1) { sendToUnity("OnRaceError", "notenough"); return; }

    const n = r.round + 1;
    const sd = crypto.getRandomValues(new Uint32Array(1))[0] & 0x7fffffff;
    const sPath = `${r.path}/s`;
    r.startPending = true;
    try {
        if (n > 1) {
            const s = { n, sd, at: Math.round(serverNow() + RACE_START_DELAY_MS) };
            await set(ref(db, sPath), s);
            r.startPending = false;
            announceRaceStart(r, s);
            return;
        }
        const last = (await get(ref(db, `us/${r.uid}`))).val();
        if (last && serverNow() - last < CREATE_INTERVAL_MS) { sendToUnity("OnRaceError", "wait"); return; }
        const limit = (await get(ref(db, "cfg/raceRoomsPerDay"))).val();
        for (let attempt = 0; attempt < 3; attempt++) {
            const cnt = (await get(ref(db, "cntR"))).val();
            const today = Math.floor((serverNow() + JST_OFFSET_MS) / DAY_MS);
            const cn = (cnt && cnt.day === today) ? cnt.n + 1 : 1;
            if (typeof limit !== "number" || cn > limit) { sendToUnity("OnRaceError", "racelimit"); return; }
            const updates = {};
            const s = { n, sd, at: Math.round(serverNow() + RACE_START_DELAY_MS) };
            updates[sPath] = s;
            updates["cntR"] = { day: today, n: cn };
            updates[`us/${r.uid}`] = serverTimestamp();
            try {
                await update(ref(db), updates);
                r.startPending = false;
                announceRaceStart(r, s);
                return;
            } catch (e) {
                if (!isDenied(e)) throw e;
                // ほかのへやが同時にカウンターを増やしたときはやり直す
                const now = (await get(ref(db, "cntR"))).val();
                if (JSON.stringify(now) !== JSON.stringify(cnt)) continue;
                throw e;
            }
        }
        sendToUnity("OnRaceError", "busy");
    } catch (e) {
        log("レースをスタートできませんでした: " + e.message);
        sendToUnity("OnRaceError", isDenied(e) ? "denied" : "offline");
    } finally {
        r.startPending = false;
    }
}

// ------------------------------------------------------------
// 出る
// ------------------------------------------------------------
/**
 * へやを出る。主催者ならへやを消す。disconnect が true なら DB との接続も切る。
 * ただし主催者でも、スタート後で結果をまだ送っていない（走っている途中でやめた）ときは、
 * 残った子どうしで最後まで走れるよう、へやを消さずに切れた印だけ付ける（へやは 2 時間後に上書き可・毎朝の掃除で消える）。
 */
async function leaveRoom(disconnect) {
    const r = room;
    room = null;
    if (r) {
        stopWatching(r);
        try {
            if (r.kind === RACE_KIND) {
                // レース：主催者はへやを消す。子どもは切れた印を付ける
                const mark = r.isHost ? `${r.path}/hx` : `${r.path}/rx/${r.uid}`;
                await onDisconnect(ref(db, mark)).cancel();
                if (r.isHost) await remove(ref(db, r.path));
                else await set(ref(db, mark), true);
            } else if (r.isHost && !(r.start && !r.finalSent)) {
                await onDisconnect(ref(db, r.path)).cancel();
                await onDisconnect(ref(db, `${r.path}/x/${r.seat}`)).cancel();
                await remove(ref(db, r.path));
            } else {
                await onDisconnect(ref(db, `${r.path}/x/${r.seat}`)).cancel();
                await set(ref(db, `${r.path}/x/${r.seat}`), true);
            }
        } catch (e) {
            log("へやを出る処理に失敗しました: " + e.message);
        }
    }
    if (disconnect && db) {
        goOffline(db);
        log("接続を切りました");
    }
}

// ------------------------------------------------------------
// Unity から呼ぶ関数
// ------------------------------------------------------------
window.raceCreateRoomFromUnity = (code, odai, equip, kpm, kind) => { createRoom(code, odai, equip, kpm, kind); };
window.raceJoinRoomFromUnity = (code, equip, kpm) => { joinRoom(code, equip, kpm); };
window.raceStartFromUnity = () => { startRace(); };
window.raceSendProgressFromUnity = (count) => { sendProgress(count); };
window.raceSendFinalFromUnity = (count, miss) => { sendFinal(count, miss); };
window.raceLeaveFromUnity = () => {
    leaveRoom(true).then(() => sendToUnity("OnRaceLeft", ""));
};
