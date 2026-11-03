// ============================================================
// ネット対戦（B）の通信（Firebase Realtime Database）
// - index.html の raceConnectFromUnity から、対戦モードに入ったときだけ読み込まれる。
// - Unity からは window.race*FromUnity を呼び、結果は SendMessage('OnlineRace', ...) で返す。
// - データの形とルールは 調査_対戦通信.md と database.rules.json を参照。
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
async function createRoom(code, odai, equip, kpm) {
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
}

// ------------------------------------------------------------
// スタート（主催者だけ）
// ------------------------------------------------------------
async function startRace() {
    const r = room;
    if (!r || !r.isHost) { sendToUnity("OnRaceError", "nothost"); return; }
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
    const now = Date.now();
    if (now - r.lastProgressAt < PROGRESS_MIN_INTERVAL_MS) return;
    r.lastProgressAt = now;
    r.lastCount = Math.max(r.lastCount, Math.floor(Number(count) || 0));
    set(ref(db, `${r.path}/c/${r.seat}`), { c: r.lastCount, t: serverTimestamp() })
        .catch((e) => log("進み具合を送れませんでした: " + e.message));
}

function sendFinal(count, miss) {
    const r = room;
    if (!r || !r.start || r.finalSent) return;
    r.finalSent = true;
    const c = Math.max(r.lastCount, Math.floor(Number(count) || 0));
    set(ref(db, `${r.path}/f/${r.seat}`), { c, x: Math.floor(Number(miss) || 0) })
        .catch((e) => log("結果を送れませんでした: " + e.message));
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
            if (r.isHost && !(r.start && !r.finalSent)) {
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
window.raceCreateRoomFromUnity = (code, odai, equip, kpm) => { createRoom(code, odai, equip, kpm); };
window.raceJoinRoomFromUnity = (code, equip, kpm) => { joinRoom(code, equip, kpm); };
window.raceStartFromUnity = () => { startRace(); };
window.raceSendProgressFromUnity = (count) => { sendProgress(count); };
window.raceSendFinalFromUnity = (count, miss) => { sendFinal(count, miss); };
window.raceLeaveFromUnity = () => {
    leaveRoom(true).then(() => sendToUnity("OnRaceLeft", ""));
};
