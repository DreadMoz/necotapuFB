// ネット対戦（B）の Unity → JavaScript の橋渡し。
// 実際の通信は netrace.js（index.html の raceConnectFromUnity で読み込む）が行い、
// 結果は SendMessage('OnlineRace', ...) で Unity に返る。
// netrace.js の読み込み前に呼ばれたときは、OnRaceError("load") を返す。
mergeInto(LibraryManager.library, {
    RaceConnectJslib: function() {
        if (typeof window.raceConnectFromUnity === "function") {
            window.raceConnectFromUnity();
        } else {
            console.error("raceConnectFromUnity が見つかりません。");
            if (window.unityInstance) window.unityInstance.SendMessage('OnlineRace', 'OnRaceError', 'load');
        }
    },

    // kind は "r"（レース）か ""（対戦）
    RaceCreateRoomJslib: function(code, odai, equip, kpm, kind) {
        if (typeof window.raceCreateRoomFromUnity === "function") {
            window.raceCreateRoomFromUnity(UTF8ToString(code), UTF8ToString(odai), UTF8ToString(equip), kpm, UTF8ToString(kind));
        } else if (window.unityInstance) {
            window.unityInstance.SendMessage('OnlineRace', 'OnRaceError', 'load');
        }
    },

    RaceJoinRoomJslib: function(code, equip, kpm) {
        if (typeof window.raceJoinRoomFromUnity === "function") {
            window.raceJoinRoomFromUnity(UTF8ToString(code), UTF8ToString(equip), kpm);
        } else if (window.unityInstance) {
            window.unityInstance.SendMessage('OnlineRace', 'OnRaceError', 'load');
        }
    },

    RaceStartJslib: function() {
        if (typeof window.raceStartFromUnity === "function") {
            window.raceStartFromUnity();
        } else if (window.unityInstance) {
            window.unityInstance.SendMessage('OnlineRace', 'OnRaceError', 'load');
        }
    },

    RaceSendProgressJslib: function(count) {
        if (typeof window.raceSendProgressFromUnity === "function") {
            window.raceSendProgressFromUnity(count);
        }
    },

    RaceSendFinalJslib: function(count, miss) {
        if (typeof window.raceSendFinalFromUnity === "function") {
            window.raceSendFinalFromUnity(count, miss);
        }
    },

    RaceLeaveJslib: function() {
        if (typeof window.raceLeaveFromUnity === "function") {
            window.raceLeaveFromUnity();
        } else if (window.unityInstance) {
            // netrace.js を読み込む前なら、出る処理は不要なので、すぐに出たことにする
            window.unityInstance.SendMessage('OnlineRace', 'OnRaceLeft', '');
        }
    }
});
