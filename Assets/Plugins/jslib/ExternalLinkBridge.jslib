// 外部サイトを新しいタブで開く。
// WebGL ではボタンを押した直後の処理の中で window.open しないとポップアップとして止められるため、
// Unity のボタンの onClick から直接呼ぶこと（index.html の変更は不要）。
mergeInto(LibraryManager.library, {
    OpenUrlJslib: function(url) {
        var u = UTF8ToString(url);
        // https:// の外部サイトだけを開く
        if (u.indexOf("https://") !== 0) return;
        window.open(u, "_blank", "noopener");
    }
});
