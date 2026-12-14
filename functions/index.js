const functions = require("firebase-functions");
const admin = require("firebase-admin");
const { ServerValue } = require("firebase-admin/database");

// レガシーデータマージ用
let legacyData = null;
try {
  legacyData = require('./legacy_data.json');
} catch (e) {
  console.warn("legacy_data.json not found. Merge function will be disabled.");
}

admin.initializeApp();
const db = admin.firestore();

// ... (existing code) ...

// ユーザーデータバージョン比較関数
// ... (existing code) ...

/**
 * 旧バージョン（スプレッドシート版）からのデータマージ
 */
exports.mergeLegacyData = functions.https.onCall(async (data, context) => {
  if (!context.auth) {
    throw new functions.https.HttpsError('unauthenticated', 'ログインが必要です。');
  }

  if (!legacyData) {
    return { status: 'skipped', reason: 'no_legacy_data' };
  }

  const uid = context.auth.uid;
  const email = context.auth.token.email ? context.auth.token.email.toLowerCase() : null;

  if (!email || !legacyData[email]) {
    return { status: 'skipped', reason: 'user_not_found_in_legacy' };
  }

  const userDocRef = db.collection('users').doc(uid);
  const userDoc = await userDocRef.get();

  if (!userDoc.exists) {
    return { status: 'error', reason: 'user_doc_not_found' };
  }

  const userData = userDoc.data();
  if (userData.isLegacyMerged) {
    return { status: 'already_merged' };
  }

  const legacy = legacyData[email];
  const currentData = userData.data || {};

  // 1. シーカー（ゴールド）のマージ
  if (!currentData.Status) currentData.Status = [0, 0, 0, 0];
  currentData.Status[0] = (currentData.Status[0] || 0) + legacy.s;

  // 2. アイテムのマージ
  if (!currentData.Items) currentData.Items = new Array(256).fill(false);
  
  // legacy.i は [Item1, Item2, Item3, Item4] (文字列化されたulong)
  for (let i = 0; i < legacy.i.length; i++) {
    const val = BigInt(legacy.i[i]);
    for (let bit = 0; bit < 64; bit++) {
      if ((val & (1n << BigInt(bit))) !== 0n) {
        const itemIdx = i * 64 + bit;
        if (itemIdx < currentData.Items.length) {
          currentData.Items[itemIdx] = true;
        }
      }
    }
  }

  // 保存
  await userDocRef.set({
    data: currentData,
    isLegacyMerged: true,
    updatedAt: admin.firestore.FieldValue.serverTimestamp()
  }, { merge: true });

  console.log(`✅ User ${email} (${uid}) merged legacy data: +${legacy.s} gold`);
  return { status: 'success', mergedGold: legacy.s };
});


// ステージごとのランキング人数制限
const RANKING_LIMIT = 150;

// 奈良県e-net用の市町村グルーピング定義（nara_config.jsonから読み込む）
let NARA_CITY_GROUPS = {};
let TRANSFER_STUDENTS = {};
let TEACHERS = {};

/**
 * 設定ファイルを読み込む
 */
async function loadNaraConfig() {
  try {
    // Functions環境ではファイルシステムから直接読み込む
    const fs = require('fs');
    const path = require('path');
    const configPath = path.join(__dirname, 'nara_config.json');
    if (fs.existsSync(configPath)) {
      const config = JSON.parse(fs.readFileSync(configPath, 'utf8'));
      NARA_CITY_GROUPS = config.NARA_CITY_GROUPS;
      TRANSFER_STUDENTS = config.TRANSFER_STUDENTS;
      TEACHERS = config.TEACHERS;
      console.log("Nara config loaded successfully from file");
    } else {
      console.warn("nara_config.json not found, using empty config");
    }
  } catch (e) {
    console.error("Failed to load Nara config:", e);
  }
}

// 初期化時に読み込み
loadNaraConfig();

// メールアドレスからランキンググループ名（キー）を決定する関数
function getRankingGroupKey(email) {
  if (!email) return "unknown";

  const lowerEmail = email.toLowerCase();

  // 0. 先生リストのチェック
  if (TEACHERS[lowerEmail]) {
    return `Nara_${TEACHERS[lowerEmail]}`;
  }

  // 0.5 転校生（例外リスト）のチェック
  if (TRANSFER_STUDENTS[lowerEmail]) {
    return `Nara_${TRANSFER_STUDENTS[lowerEmail]}`;
  }

  // 1. 奈良県e-netドメインの場合
  if (lowerEmail.endsWith("@e-net.nara.jp")) {
    const prefix = lowerEmail.substring(0, 3); // 先頭3文字

    // 定義表から検索
    for (const [cityName, prefixes] of Object.entries(NARA_CITY_GROUPS)) {
      if (prefixes.includes(prefix)) {
        return `Nara_${cityName}`; // 例: Nara_City_MY
      }
    }
    // 定義にない場合は "Nara_Other"
    return "Nara_Other";
  }

  // 1.5 奈良県e-netドメイン（サブドメインあり）の場合
  if (lowerEmail.endsWith(".e-net.nara.jp")) {
    const parts = lowerEmail.split("@");
    if (parts.length === 2) {
      const domainParts = parts[1].split(".");
      // [prefix].e-net.nara.jp の形式を想定
      if (domainParts.length >= 4) {
        const prefix = domainParts[0];
        for (const [cityName, prefixes] of Object.entries(NARA_CITY_GROUPS)) {
          if (prefixes.includes(prefix)) {
            return `Nara_${cityName}`;
          }
        }
      }
    }
    return "Nara_Other";
  }

  // 2. それ以外の場合：ドメイン名をそのままグループキーにする
  const parts = lowerEmail.split("@");
  if (parts.length === 2) {
    return parts[1]; // 例: gmail.com
  }

  return "unknown";
}

// ランキングエントリーデータを作成するヘルパー関数
function createRankEntry(doc) {
  const userData = doc.data();
  const data = userData.data; // SaveData構造
  if (!data || !data.Status) return null;

  return {
    Uid: doc.id,
    FirstName: data.UserName || "名無し",
    Kpm: data.Status[3] || 0,
    NicknameNo: (data.Equipment && data.Equipment.length > 6) ? data.Equipment[6] : 0,
    RightHand: (data.Equipment && data.Equipment.length > 0) ? data.Equipment[0] : 0,
    Head: (data.Equipment && data.Equipment.length > 1) ? data.Equipment[1] : 0,
    Glasses: (data.Equipment && data.Equipment.length > 2) ? data.Equipment[2] : 0,
    LeftHand: (data.Equipment && data.Equipment.length > 3) ? data.Equipment[3] : 0,
    CatBody: (data.Equipment && data.Equipment.length > 4) ? data.Equipment[4] : 0,
    CatFace: (data.Equipment && data.Equipment.length > 5) ? data.Equipment[5] : 0,
    BackpackType: (data.Equipment && data.Equipment.length > 7) ? data.Equipment[7] : 0,
    
    // マージ判定用
    UpdatedAt: userData.updatedAt ? userData.updatedAt.toDate() : new Date(0)
  };
}

// テスト用：ブラウザから叩ける手動実行関数
exports.testDailyRanking = functions.https.onRequest(async (req, res) => {
  try {
    // テスト時は「昨日以降」ではなく「全期間」を対象にするオプションなどを渡せますが、
    // 今回はロジック通り「昨日以降の更新」のみ処理します。
    // ※もし強制的に全再構築したい場合はロジック内のフラグをいじってください。
    await runDailyRankingLogic();
    res.send("バッチ実行完了！Firestoreを確認してください。");
  } catch (e) {
    console.error(e);
    res.status(500).send(`Error: ${e.message}`);
  }
});

// 本番用：毎日AM4時に実行されるスケジューラー
exports.updateDailyRanking = functions.pubsub
  .schedule("0 4 * * *")
  .timeZone("Asia/Tokyo")
  .onRun(async (context) => {
    await runDailyRankingLogic();
    // 対戦のへやの掃除（失敗してもランキングには影響させない）
    try {
      await cleanupRaceRooms();
    } catch (e) {
      console.error("対戦のへやの掃除に失敗しました:", e);
    }
    return null;
  });

// 対戦のへや（Realtime Database）の掃除
// r/{p}/{code}: 作成時刻 t が2時間より前（t が無い壊れたへやも）を削除
// u/{uid}: 作成時刻が1日より前のものを削除
const RACE_DB_URL = "https://necotapufb-default-rtdb.asia-southeast1.firebasedatabase.app";
async function cleanupRaceRooms() {
  const rdb = admin.app().database(RACE_DB_URL);
  const now = Date.now();
  const roomLimit = now - 2 * 60 * 60 * 1000;
  const userLimit = now - 24 * 60 * 60 * 1000;
  const updates = {};
  let roomCount = 0;
  let userCount = 0;

  const rSnap = await rdb.ref("r").once("value");
  rSnap.forEach(prefixSnap => {
    prefixSnap.forEach(roomSnap => {
      const t = roomSnap.child("t").val();
      if (typeof t !== "number" || t < roomLimit) {
        updates[`r/${prefixSnap.key}/${roomSnap.key}`] = null;
        roomCount++;
      }
    });
  });

  const uSnap = await rdb.ref("u").once("value");
  uSnap.forEach(userSnap => {
    const t = userSnap.val();
    if (typeof t !== "number" || t < userLimit) {
      updates[`u/${userSnap.key}`] = null;
      userCount++;
    }
  });

  if (roomCount + userCount > 0) {
    await rdb.ref().update(updates);
  }
  console.log(`対戦のへやを ${roomCount} 件、作成記録を ${userCount} 件 消しました`);
}

// ランキング集計ロジック本体（曜日による分岐あり）
async function runDailyRankingLogic() {
  const now = new Date();
  // JSTにするために9時間足す（Firebase Functionsのサーバー時間はUTC）
  // タイムゾーン考慮が必要だが、簡易的にUTC+9hの曜日で判定
  const jstNow = new Date(now.getTime() + 9 * 60 * 60 * 1000);
  const dayOfWeek = jstNow.getUTCDay(); // 0:Sun, 1:Mon, ..., 6:Sat

  // 月曜日(1)ならWeekly組み換え、それ以外はDaily更新
  const isWeeklyRebuild = (dayOfWeek === 1);
  const modeName = isWeeklyRebuild ? "Weekly組み換え（フル再構築）" : "Daily更新（情報のみ更新）";
  
  console.log(`ランキング集計バッチ開始: ${modeName} - 曜日:${dayOfWeek}`);

  // 1. 既存の全ランキングリストを取得 (rankingsコレクション全件)
  // ※ステージ数分 (M Read)
  const rankingsSnapshot = await db.collection("rankings").get();
  
  // 既存リストをメモリに展開
  // Map<DocID, { list: entry[], groupKey: string, stageId: number }>
  const existingRankings = new Map();

  // ユーザーがどのステージにいるかを高速検索するためのマップ
  // Map<Uid, { groupKey: string, stageId: number, docId: string }>
  const userLocationMap = new Map();

  rankingsSnapshot.forEach(doc => {
    const data = doc.data();
    if (data.rankingList) {
      existingRankings.set(doc.id, {
        list: data.rankingList,
        groupKey: data.groupKey,
        stageId: data.stageId
      });

      // ユーザー位置情報を記録
      data.rankingList.forEach(entry => {
        userLocationMap.set(entry.Uid, {
          groupKey: data.groupKey,
          stageId: data.stageId,
          docId: doc.id
        });
      });
    }
  });

  console.log(`既存ランキング取得: ${existingRankings.size} ステージ分`);

  // 2. 「昨日更新されたユーザー」を取得 (Active User Only)
  // 基準: 現在時刻 - 24時間 (余裕を見て25時間)
  const yesterday = new Date();
  yesterday.setHours(yesterday.getHours() - 25); 

  // 初回起動判定: もし既存ランキングが0件なら、強制的にWeeklyモード（全取得）にする
  let isFullBuild = (existingRankings.size === 0);
  if (isFullBuild) {
    console.log("初回構築のため、強制的にフル再構築モードで実行します。");
  }

  let usersQuery = db.collection("users");
  
  if (!isFullBuild) {
    console.log(`差分取得: ${yesterday.toISOString()} 以降の更新データを取得`);
    usersQuery = usersQuery.where('updatedAt', '>', yesterday);
  } else {
    console.log("全ユーザーを取得します");
  }

  const usersSnapshot = await usersQuery.get();
  console.log(`更新対象ユーザー数: ${usersSnapshot.size}件`);

  if (usersSnapshot.empty && !isFullBuild) {
    console.log("更新対象なし。終了します。");
    return;
  }

  const batch = db.batch();
  let writeCount = 0;
  const allBorderlines = {}; // ボーダーライン情報

  if (isWeeklyRebuild || isFullBuild) {
    // ==========================================
    // A. Weekly Mode: 全員まとめて再ソート＆再分配
    // ==========================================
    
    // Map<GroupKey, Map<Uid, Entry>>
    const mergedEntriesByGroup = new Map();

    // 1. 既存データをグループごとに展開
    existingRankings.forEach((val) => {
      if (!mergedEntriesByGroup.has(val.groupKey)) {
        mergedEntriesByGroup.set(val.groupKey, new Map());
      }
        val.list.forEach(entry => {
        mergedEntriesByGroup.get(val.groupKey).set(entry.Uid, entry);
        });
    });

    // 2. 更新データをマージ（グループ移動対応）
    usersSnapshot.forEach(doc => {
      const entry = createRankEntry(doc);
      if (!entry) return;
      
      const userData = doc.data().data || {};
      const newGroupKey = getRankingGroupKey(userData.Email);
      
      // 既存の場所を探す
      const oldLocation = userLocationMap.get(entry.Uid);
      
      if (oldLocation && oldLocation.groupKey !== newGroupKey) {
        // グループが変わった場合、古いグループから削除
        console.log(`Weekly: ユーザー ${entry.Uid} がグループ移動: ${oldLocation.groupKey} -> ${newGroupKey}`);
        const oldGroupEntries = mergedEntriesByGroup.get(oldLocation.groupKey);
        if (oldGroupEntries) {
          oldGroupEntries.delete(entry.Uid);
        }
      }
      
      // 新しいグループに追加/更新
      if (!mergedEntriesByGroup.has(newGroupKey)) {
        mergedEntriesByGroup.set(newGroupKey, new Map());
      }
      mergedEntriesByGroup.get(newGroupKey).set(entry.Uid, entry);
    });

    // 3. マージ処理と保存
    const allGroupKeys = Array.from(mergedEntriesByGroup.keys());

    for (const groupKey of allGroupKeys) {
      const groupEntries = mergedEntriesByGroup.get(groupKey);
      if (!groupEntries || groupEntries.size === 0) continue;

      // 配列化＆ソート
      let entries = Array.from(groupEntries.values());
      entries.sort((a, b) => b.Kpm - a.Kpm); // KPM降順

      // ステージ分割保存
      let stageIndex = 0;
      const groupBorders = {};

      for (let i = 0; i < entries.length; i += RANKING_LIMIT) {
        const stageEntries = entries.slice(i, i + RANKING_LIMIT);
        
        stageEntries.forEach((entry, idx) => {
          entry.Ranking = i + idx + 1;
        });

        const docId = `${groupKey}_stage_${stageIndex}`;
        const docRef = db.collection("rankings").doc(docId);

        batch.set(docRef, {
          rankingList: stageEntries,
          updatedAt: admin.firestore.FieldValue.serverTimestamp(),
          groupKey: groupKey,
          stageId: stageIndex
        });
        writeCount++;

        const lastEntry = stageEntries[stageEntries.length - 1];
        groupBorders[stageIndex] = lastEntry ? lastEntry.Kpm : 0;
        stageIndex++;
      }
      allBorderlines[groupKey] = groupBorders;
    }

  } else {
    // ==========================================
    // B. Daily Mode: 情報更新のみ（グループ移動対応）
    // ==========================================
    
    usersSnapshot.forEach(doc => {
      const newEntry = createRankEntry(doc);
      if (!newEntry) return;

      const userData = doc.data().data || {};
      const newGroupKey = getRankingGroupKey(userData.Email);
      const location = userLocationMap.get(newEntry.Uid);
      
      if (location) {
        // 既存ユーザー
        if (location.groupKey !== newGroupKey) {
          // 【重要】グループが変わった場合、古いグループから削除し、新しいグループの末尾に追加
          console.log(`Daily: ユーザー ${newEntry.Uid} がグループ移動を検知: ${location.groupKey} -> ${newGroupKey}`);
          
          // 旧グループから削除
          const oldStageData = existingRankings.get(location.docId);
          if (oldStageData) {
            oldStageData.list = oldStageData.list.filter(e => e.Uid !== newEntry.Uid);
            oldStageData.isDirty = true;
          }
          
          // 新グループの最終ステージを探す
          let targetDocId = null;
          let maxStageId = -1;
          existingRankings.forEach((val, docId) => {
            if (val.groupKey === newGroupKey && val.stageId > maxStageId) {
              maxStageId = val.stageId;
              targetDocId = docId;
            }
          });

          if (targetDocId) {
            const newStageData = existingRankings.get(targetDocId);
            newEntry.Ranking = 9999;
            newStageData.list.push(newEntry);
            newStageData.isDirty = true;
          } else {
            // 新グループがまだ存在しない場合
            const newDocId = `${newGroupKey}_stage_0`;
            newEntry.Ranking = 1;
            existingRankings.set(newDocId, {
              list: [newEntry],
              groupKey: newGroupKey,
              stageId: 0,
              isDirty: true
            });
          }
        } else {
          // 同一グループ内の更新
          const stageData = existingRankings.get(location.docId);
          if (stageData) {
            const list = stageData.list;
            const idx = list.findIndex(e => e.Uid === newEntry.Uid);
            if (idx !== -1) {
              const originalRanking = list[idx].Ranking;
              list[idx] = newEntry;
              list[idx].Ranking = originalRanking;
              stageData.isDirty = true;
            }
          }
        }
      } else {
        // 完全な新規ユーザー（一番下のステージに追加）
        let targetDocId = null;
        let maxStageId = -1;
        existingRankings.forEach((val, docId) => {
          if (val.groupKey === newGroupKey && val.stageId > maxStageId) {
            maxStageId = val.stageId;
            targetDocId = docId;
          }
        });

        if (targetDocId) {
          const stageData = existingRankings.get(targetDocId);
          newEntry.Ranking = 9999;
          stageData.list.push(newEntry);
          stageData.isDirty = true;
        } else {
          const newDocId = `${newGroupKey}_stage_0`;
          newEntry.Ranking = 1;
          existingRankings.set(newDocId, {
            list: [newEntry],
            groupKey: newGroupKey,
            stageId: 0,
            isDirty: true
          });
        }
      }
    });

    // 変更があったステージのみ保存
    existingRankings.forEach((val, docId) => {
      if (val.isDirty) {
        const docRef = db.collection("rankings").doc(docId);
        batch.set(docRef, {
          rankingList: val.list,
          updatedAt: admin.firestore.FieldValue.serverTimestamp(),
          groupKey: val.groupKey,
          stageId: val.stageId
        });
        writeCount++;
        
        if (!allBorderlines[val.groupKey]) allBorderlines[val.groupKey] = {};
        const lastEntry = val.list[val.list.length - 1];
        allBorderlines[val.groupKey][val.stageId] = lastEntry ? lastEntry.Kpm : 0;
      }
    });
  }

  // 5. ボーダーライン情報の保存
  for (const [groupKey, borders] of Object.entries(allBorderlines)) {
    const borderDocRef = db.collection("system").doc(`ranking_borders_${groupKey}`);
    batch.set(borderDocRef, {
      borders: borders,
      updatedAt: admin.firestore.FieldValue.serverTimestamp()
    }, { merge: true });
    writeCount++;
  }

  // コミット
  await batch.commit();
  console.log(`ランキング集計完了(${modeName}): ${writeCount}件の書き込みを実行しました。`);
}

// ============================================================
// イベント用ランキング（奈良教育DXイベント）
// - 設計は 設計_イベント.md、実装計画は 調査_イベント①計画.md を参照。
// - 会場の端末は Firebase にログインせず、通行証（tid と tok）を付けて呼ぶ。
// - ev/ への書き込みは、ここの関数だけが行う（RTDB のルールでは全部禁止）。
// - 想定内の断り（受付時間外・通行証が無効など）は例外にせず { ok:false, code } で返す。
// ============================================================
const crypto = require("crypto");
const evFn = functions.region("asia-northeast1");

const EV_PEND_MAX = 20;                   // 1 イベントの登録待ちの上限
const EV_PEND_MS = 10 * 60 * 1000;        // 登録待ちの有効期限
const EV_LATE_MS = 15 * 60 * 1000;        // 受付終了後に送り直しを受け付ける時間
const EV_SUBMIT_GAP_MS = 15 * 1000;       // 同じ端末から記録を送れる最短の間隔
const EV_NAME_MS = 10 * 60 * 1000;        // 記録を作ってから名前を付けられる時間
const EV_OPEN_MAX_MS = 48 * 60 * 60 * 1000; // 終了予定時刻として指定できる先の上限
const EV_TOP = 10;                        // 順位を出す範囲
const EV_KPM_MAX = 2000;
const EV_DIVS = ["s", "h", "a", "o"];     // 部門（s: 小学生、h: 中学生・高校生、a: 大人、o: シニア）
const EV_GOALS_DEF = [10000, 50000, 100000]; // みんなのたぷたぷの目標の初期値
const EV_GOALS_MAX = 5;
const EV_GOAL_LIMIT = 10000000;

const EV_RE_ID = /^[a-z0-9]{6,12}$/;
const EV_RE_PAIR = /^[A-Za-z0-9_-]{20}$/;
const EV_RE_TID = /^[A-Za-z0-9_-]{12}$/;
const EV_RE_TOK = /^[A-Za-z0-9_-]{43}$/;
const EV_RE_RID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;
const EV_RE_EQUIP = /^-?\d{1,6}(,-?\d{1,6}){7}$/;
const EV_RE_NAME = /^[ぁ-んー]{1,6}$/;
const EV_RE_SCHOOL = /^([A-Z][0-9]{12}|OTHER)$/;   // 学校の code（文部科学省の学校コード、または OTHER）。空は所属なし

function evDb() {
  return admin.app().database(RACE_DB_URL);
}

function evRandom(bytes) {
  return crypto.randomBytes(bytes).toString("base64url");
}

function evHash(tok) {
  return crypto.createHash("sha256").update(tok).digest("hex");
}

// JST の日付（YYYYMMDD の数値）
function evJstDate(ms) {
  const d = new Date(ms + 9 * 60 * 60 * 1000);
  return d.getUTCFullYear() * 10000 + (d.getUTCMonth() + 1) * 100 + d.getUTCDate();
}

// 並べ替え用の値。Kpm が同じなら先に出した記録が大きくなる
function evSortKey(k, t) {
  return k * 1e10 + (1e10 - Math.floor(t / 1000));
}

// 受付の状態："open"（受付中）/ "late"（受付終了後の猶予中）/ "closed" / "ended"
function evAcceptState(info, now) {
  if (!info || info.ended) return "ended";
  const closeTime = info.open ? (info.closeAt || 0) : (info.closedAt || 0);
  if (info.open && now < closeTime) return "open";
  if (closeTime > 0 && now >= closeTime && now < closeTime + EV_LATE_MS) return "late";
  return "closed";
}

function evIsDiv(div) {
  return EV_DIVS.indexOf(div) >= 0;
}

// イベント情報を読む。無ければ null
async function evGetInfo(id) {
  if (typeof id !== "string" || !EV_RE_ID.test(id)) return null;
  const snap = await evDb().ref(`ev/${id}/info`).once("value");
  return snap.exists() ? snap.val() : null;
}

// 通行証を確かめる。正しければ端末の情報、違えば null
async function evCheckPass(id, tid, tok) {
  if (typeof tid !== "string" || !EV_RE_TID.test(tid)) return null;
  if (typeof tok !== "string" || !EV_RE_TOK.test(tok)) return null;
  const snap = await evDb().ref(`ev/${id}/term/${tid}`).once("value");
  const term = snap.val();
  if (!term || typeof term.hash !== "string") return null;
  const a = Buffer.from(term.hash, "hex");
  const b = Buffer.from(evHash(tok), "hex");
  if (a.length !== b.length || !crypto.timingSafeEqual(a, b)) return null;
  return term;
}

// 部門の上位 10 件（順位の高い順）。s の索引で 10 件だけ読む
async function evTop(id, div) {
  const snap = await evDb().ref(`ev/${id}/e/${div}`).orderByChild("s").limitToLast(EV_TOP).once("value");
  const list = [];
  snap.forEach(c => { list.push(Object.assign({ rid: c.key }, c.val())); });
  list.sort((x, y) => y.s - x.s);
  return list;
}

// 記録の順位の返事（10 位以内か、順位、10 位まであと何 Kpm か）
async function evRankResult(id, div, rid, rec) {
  const top = await evTop(id, div);
  const idx = top.findIndex(r => r.rid === rid);
  if (idx >= 0) return { ok: true, top10: true, rank: idx + 1, gap: 0, late: !!rec.late };
  const tenth = top[top.length - 1];
  // 同じ Kpm なら先の記録が上なので、10 位を抜くには 1 多く要る
  const gap = tenth ? Math.max(1, tenth.k + 1 - rec.k) : 0;
  return { ok: true, top10: false, rank: null, gap: gap, late: !!rec.late };
}

// 端末：登録待ちを作る
exports.evJoin = evFn.https.onCall(async (data) => {
  const id = data && data.id;
  const info = await evGetInfo(id);
  if (!info || info.ended) return { ok: false, code: "noevent" };
  if (!info.join) return { ok: false, code: "nojoin" };

  const now = Date.now();
  const pairId = evRandom(15);
  let code = null;
  let full = false;
  await evDb().ref(`ev/${id}/pend`).transaction(cur => {
    const pend = cur || {};
    Object.keys(pend).forEach(k => {
      if (!pend[k] || typeof pend[k].t !== "number" || pend[k].t < now - EV_PEND_MS) delete pend[k];
    });
    full = Object.keys(pend).length >= EV_PEND_MAX;
    if (full) return pend;
    const used = new Set(Object.values(pend).map(p => p.code));
    do {
      code = String(crypto.randomInt(0, 10000)).padStart(4, "0");
    } while (used.has(code));
    pend[pairId] = { code: code, t: now };
    return pend;
  });
  if (full) return { ok: false, code: "full" };
  return { ok: true, pairId: pairId, pin: code };
});

// 端末：承認されたかを確かめる。承認済みなら通行証を 1 回だけ返す
exports.evJoinStatus = evFn.https.onCall(async (data) => {
  const id = data && data.id;
  const pairId = data && data.pairId;
  if (typeof id !== "string" || !EV_RE_ID.test(id) || typeof pairId !== "string" || !EV_RE_PAIR.test(pairId)) {
    return { ok: false, code: "bad" };
  }
  const now = Date.now();
  let taken = null;
  let state = "gone";
  await evDb().ref(`ev/${id}/pend/${pairId}`).transaction(cur => {
    taken = null;
    // 最初の呼び出しは手元に値が無く null のことがある。null を書けばサーバーの値で呼び直される
    if (!cur) { state = "gone"; return null; }
    if (typeof cur.t !== "number" || cur.t < now - EV_PEND_MS) { state = "gone"; return null; }
    if (cur.tok) { state = "ok"; taken = cur; return null; }
    state = "wait";
    return; // 変更しない
  });
  if (state === "ok" && taken) {
    return { ok: true, state: "ok", tid: taken.tid, tok: taken.tok, label: taken.label || "" };
  }
  return { ok: true, state: state };
});

// 端末：受付の状態とゴースト用の記録
exports.evInfo = evFn.https.onCall(async (data) => {
  const id = data && data.id;
  const info = await evGetInfo(id);
  if (!info) return { ok: false, code: "noevent" };
  const term = await evCheckPass(id, data.tid, data.tok);
  if (!term) return { ok: false, code: "pass" };

  const now = Date.now();
  const ghosts = {};
  const pick = r => (r ? { k: r.k, e: r.e } : null);
  const [tops, totSnap] = await Promise.all([
    Promise.all(EV_DIVS.map(div => evTop(id, div))),
    evDb().ref(`ev/${id}/tot`).once("value"),
  ]);
  EV_DIVS.forEach((div, i) => {
    const top = tops[i];
    ghosts[div] = { top: pick(top[0]), tenth: pick(top[top.length - 1]), count: top.length };
  });
  const tot = typeof totSnap.val() === "number" ? totSnap.val() : 0;
  const goals = Array.isArray(info.goals) && info.goals.length > 0 ? info.goals : EV_GOALS_DEF;
  return {
    ok: true,
    name: info.name || "",
    state: evAcceptState(info, now),
    closeAt: info.open ? (info.closeAt || 0) : 0,
    label: term.label || "",
    now: now,
    ghosts: ghosts,
    tot: tot,
    goals: goals,
  };
});

// 端末：記録を送る
exports.evSubmit = evFn.https.onCall(async (data) => {
  const id = data && data.id;
  const info = await evGetInfo(id);
  if (!info) return { ok: false, code: "noevent" };
  const { tid, tok, div, rid, k, e } = data;
  if (!evIsDiv(div) || typeof rid !== "string" || !EV_RE_RID.test(rid) ||
      !Number.isInteger(k) || k < 0 || k > EV_KPM_MAX ||
      typeof e !== "string" || !EV_RE_EQUIP.test(e)) {
    return { ok: false, code: "bad" };
  }
  const term = await evCheckPass(id, tid, tok);
  if (!term) return { ok: false, code: "pass" };

  const recRef = evDb().ref(`ev/${id}/e/${div}/${rid}`);

  // 送り直し：同じ記録 ID がすでにあれば、前回と同じ返事をする
  const oldSnap = await recRef.once("value");
  if (oldSnap.exists()) {
    const old = oldSnap.val();
    if (old.m !== tid) return { ok: false, code: "bad" };
    return evRankResult(id, div, rid, old);
  }

  const now = Date.now();
  const state = evAcceptState(info, now);
  if (state !== "open" && state !== "late") return { ok: false, code: state };

  // 同じ端末からの連続送信を断る（端末は待って送り直す）
  let wait = 0;
  const gapRes = await evDb().ref(`ev/${id}/term/${tid}`).transaction(cur => {
    wait = 0;
    if (!cur) return null; // 取り消された端末（最初の null のときはサーバーの値で呼び直される）
    const last = typeof cur.last === "number" ? cur.last : 0;
    if (now - last < EV_SUBMIT_GAP_MS) { wait = EV_SUBMIT_GAP_MS - (now - last); return; }
    cur.last = now;
    return cur;
  });
  if (!gapRes.snapshot.exists()) return { ok: false, code: "pass" };
  if (wait > 0) return { ok: false, code: "wait", waitMs: wait };

  const rec = { k: k, e: e, n: "", d: evJstDate(now), t: now, m: tid, s: evSortKey(k, now) };
  if (state === "late") rec.late = true;
  const res = await recRef.transaction(cur => (cur ? undefined : rec));
  const saved = res.snapshot.val();
  if (!res.committed && saved && saved.m !== tid) return { ok: false, code: "bad" };
  // みんなのたぷたぷの合計：新しく書けたときだけ足す（送り直しでは足さない）
  if (res.committed && k > 0) {
    await evDb().ref(`ev/${id}/tot`).set(ServerValue.increment(k));
  }
  return evRankResult(id, div, rid, saved || rec);
});

// 端末：10 位以内の記録に名前（と、小学生・中高生の部は学校の code）を付ける
exports.evName = evFn.https.onCall(async (data) => {
  const id = data && data.id;
  const info = await evGetInfo(id);
  if (!info || info.ended) return { ok: false, code: "ended" };
  const { tid, tok, div, rid, n } = data;
  const c = data.c === undefined || data.c === null ? "" : data.c;
  if (!evIsDiv(div) || typeof rid !== "string" || !EV_RE_RID.test(rid) ||
      typeof n !== "string" || !EV_RE_NAME.test(n) ||
      typeof c !== "string" || (c !== "" && !EV_RE_SCHOOL.test(c))) {
    return { ok: false, code: "bad" };
  }
  const term = await evCheckPass(id, tid, tok);
  if (!term) return { ok: false, code: "pass" };

  const recRef = evDb().ref(`ev/${id}/e/${div}/${rid}`);
  const snap = await recRef.once("value");
  const rec = snap.val();
  if (!rec || rec.m !== tid) return { ok: false, code: "bad" };
  if (Date.now() - rec.t > EV_NAME_MS) return { ok: false, code: "late" };
  const top = await evTop(id, div);
  if (!top.some(r => r.rid === rid)) return { ok: false, code: "notop" };
  // 学校は小学生（s）・中高生（h）の部だけ保存する。空のときは何も持たない
  await recRef.update({ n: n, c: (div === "s" || div === "h") && c !== "" ? c : null });
  return { ok: true };
});

// 主催者：イベントの管理（cfg/evAdmins/{uid} が true の人だけ）
exports.evAdmin = evFn.https.onCall(async (data, context) => {
  if (!context.auth) {
    throw new functions.https.HttpsError("unauthenticated", "ログインが必要です。");
  }
  const uid = context.auth.uid;
  const adminSnap = await evDb().ref(`cfg/evAdmins/${uid}`).once("value");
  if (adminSnap.val() !== true) {
    throw new functions.https.HttpsError("permission-denied", "主催者として登録されていません。");
  }

  const op = data && data.op;
  const now = Date.now();
  const rdb = evDb();

  if (op === "create") {
    const name = typeof data.name === "string" ? data.name.trim().slice(0, 40) : "";
    if (!name) return { ok: false, code: "bad" };
    let id;
    do {
      id = crypto.randomBytes(4).toString("hex");
    } while ((await rdb.ref(`ev/${id}/info`).once("value")).exists());
    await rdb.ref().update({
      [`ev/${id}/info`]: { name: name, h: uid, open: false, join: false, ended: false, closeAt: 0, t: now, goals: EV_GOALS_DEF },
      [`evl/${id}`]: { name: name, t: now },
    });
    return { ok: true, id: id };
  }

  const id = data && data.id;
  const info = await evGetInfo(id);
  if (!info) return { ok: false, code: "noevent" };
  const base = `ev/${id}`;
  const divOk = evIsDiv(data.div) && typeof data.rid === "string" && EV_RE_RID.test(data.rid);

  switch (op) {
    case "setJoin":
      if (info.ended) return { ok: false, code: "ended" };
      await rdb.ref(`${base}/info/join`).set(!!data.on);
      return { ok: true };

    case "clearPend":
      await rdb.ref(`${base}/pend`).remove();
      return { ok: true };

    case "open": {
      if (info.ended) return { ok: false, code: "ended" };
      const closeAt = data.closeAt;
      if (!Number.isInteger(closeAt) || closeAt <= now || closeAt > now + EV_OPEN_MAX_MS) {
        return { ok: false, code: "bad" };
      }
      await rdb.ref(`${base}/info`).update({ open: true, closeAt: closeAt, closedAt: null });
      return { ok: true };
    }

    case "close": {
      const closedAt = info.open ? Math.min(now, info.closeAt || now) : (info.closedAt || now);
      await rdb.ref(`${base}/info`).update({ open: false, closedAt: closedAt });
      return { ok: true };
    }

    case "approve": {
      if (info.ended) return { ok: false, code: "ended" };
      const pin = data.pin;
      const label = typeof data.label === "string" ? data.label.trim().slice(0, 10) : "";
      if (typeof pin !== "string" || !/^\d{4}$/.test(pin)) return { ok: false, code: "bad" };
      const pendSnap = await rdb.ref(`${base}/pend`).once("value");
      let pairId = null;
      pendSnap.forEach(c => {
        const p = c.val();
        if (p && p.code === pin && !p.tok && typeof p.t === "number" && p.t >= now - EV_PEND_MS) pairId = c.key;
      });
      if (!pairId) return { ok: false, code: "nopin" };
      const tid = evRandom(9);
      const tok = evRandom(32);
      await rdb.ref().update({
        [`${base}/term/${tid}`]: { hash: evHash(tok), label: label, t: now },
        [`${base}/pend/${pairId}/tok`]: tok,
        [`${base}/pend/${pairId}/tid`]: tid,
        [`${base}/pend/${pairId}/label`]: label,
      });
      return { ok: true, tid: tid };
    }

    case "revoke":
      if (typeof data.tid !== "string" || !EV_RE_TID.test(data.tid)) return { ok: false, code: "bad" };
      await rdb.ref(`${base}/term/${data.tid}`).remove();
      return { ok: true };

    case "delName":
      if (!divOk) return { ok: false, code: "bad" };
      if (!(await rdb.ref(`${base}/e/${data.div}/${data.rid}`).once("value")).exists()) return { ok: false, code: "norec" };
      await rdb.ref(`${base}/e/${data.div}/${data.rid}`).update({ n: "", c: null });   // 名前と一緒に学校も消す
      return { ok: true };

    case "setGoals": {
      const g = data.goals;
      if (!Array.isArray(g) || g.length < 1 || g.length > EV_GOALS_MAX ||
          !g.every((v, i) => Number.isInteger(v) && v >= 1 && v <= EV_GOAL_LIMIT && (i === 0 || v > g[i - 1]))) {
        return { ok: false, code: "bad" };
      }
      await rdb.ref(`${base}/info/goals`).set(g);
      return { ok: true };
    }

    case "setTot": {
      const t = data.tot;
      if (!Number.isInteger(t) || t < 0 || t > 2000000000) return { ok: false, code: "bad" };
      await rdb.ref(`${base}/tot`).set(t);
      return { ok: true };
    }

    case "delRec":
      if (!divOk) return { ok: false, code: "bad" };
      await rdb.ref(`${base}/e/${data.div}/${data.rid}`).remove();
      return { ok: true };

    case "end": {
      const closedAt = info.open ? Math.min(now, info.closeAt || now) : (info.closedAt || now);
      await rdb.ref().update({
        [`${base}/info/ended`]: true,
        [`${base}/info/open`]: false,
        [`${base}/info/join`]: false,
        [`${base}/info/closedAt`]: closedAt,
        [`${base}/term`]: null,
        [`${base}/pend`]: null,
      });
      return { ok: true };
    }

    default:
      return { ok: false, code: "bad" };
  }
});
