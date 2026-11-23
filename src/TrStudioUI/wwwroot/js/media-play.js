/* REQ-UI-122 (owner run of 23 Nov 2026, part 6): one press on a clip's play button loads the clip and
   starts it. AssetMedia calls trStudioMedia.play(videoElement) once the clip's data is in place. A refusal
   (a browser that will not start media without a fresh press) leaves the player's own controls on view. */
(function () {
  window.trStudioMedia = {
    play: function (el) {
      if (!el || typeof el.play !== "function") return false;
      try {
        var p = el.play();
        if (p && typeof p.catch === "function") p.catch(function () { });
        return true;
      } catch (e) {
        return false;
      }
    }
  };
})();
