// イベント用ランキング（②端末）の Unity → JavaScript の橋渡し。
// 実際の通信と送り直しは index.html の evXxxFromUnity が行い、
// 結果は SendMessage('EventManager', 'OnEvInfo' / 'OnEvSubmit' / 'OnEvName', json) で Unity に返る。
// 通行証（tok）は Unity に渡さず、JavaScript だけが持つ。
mergeInto(LibraryManager.library, {
    // イベントの端末なら {"id":"...","label":"..."} を返す。そうでなければ空文字。
    EvGetPassJslib: function() {
        var s = "";
        if (typeof window.evGetPassFromUnity === "function") {
            s = window.evGetPassFromUnity() || "";
        }
        var size = lengthBytesUTF8(s) + 1;
        var ptr = _malloc(size);
        stringToUTF8(s, ptr, size);
        return ptr;
    },

    EvInfoJslib: function() {
        if (typeof window.evInfoFromUnity === "function") {
            window.evInfoFromUnity();
        } else if (window.unityInstance) {
            window.unityInstance.SendMessage('EventManager', 'OnEvInfo', '{"ok":false,"code":"net"}');
        }
    },

    // div は "s" か "j"、rid は記録 ID（UUID）、k は Kpm、e は装備（8 つの数字をカンマ区切り）
    EvSubmitJslib: function(div, rid, k, e) {
        if (typeof window.evSubmitFromUnity === "function") {
            window.evSubmitFromUnity(UTF8ToString(div), UTF8ToString(rid), k, UTF8ToString(e));
        } else if (window.unityInstance) {
            window.unityInstance.SendMessage('EventManager', 'OnEvSubmit', '{"ok":false,"code":"net"}');
        }
    },

    // c は学校の code（「その他」は OTHER、聞かないときは空）
    EvNameJslib: function(div, rid, n, c) {
        if (typeof window.evNameFromUnity === "function") {
            window.evNameFromUnity(UTF8ToString(div), UTF8ToString(rid), UTF8ToString(n), UTF8ToString(c));
        }
    },

    // 通行証が無効だったとき、端末から通行証を消す
    EvForgetPassJslib: function() {
        if (typeof window.evForgetPassFromUnity === "function") {
            window.evForgetPassFromUnity();
        }
    }
});
