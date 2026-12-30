// The chapter list of the video tutorial, read from the .vtt file next to the video, so a new video needs no change here.
document$.subscribe(() => {
  const box = document.querySelector(".mf-video");
  if (!box || box.dataset.ready) return;
  box.dataset.ready = "1";

  const video = box.querySelector("video");
  const nav = box.querySelector(".mf-video__chapters");
  const list = nav.querySelector("ol");
  const buttons = [];

  // With <source>, a failed download is reported there and not on the video.
  video.querySelector("source").addEventListener("error", () => { box.querySelector(".mf-video__error").hidden = false; });

  const seconds = t => t.split(":").reduce((sum, part) => sum * 60 + Number(part), 0);
  const label = s => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, "0")}`;

  const showCurrent = () => {
    const current = buttons.findLast(b => b.start <= video.currentTime + 0.1);
    for (const b of buttons) {
      if (b === current && video.played.length) b.button.setAttribute("aria-current", "true");
      else b.button.removeAttribute("aria-current");
    }
  };

  fetch(box.dataset.chapters)
    .then(r => r.ok ? r.text() : Promise.reject(new Error(r.status)))
    .then(vtt => {
      for (const [, start, title] of vtt.matchAll(/^([\d:.]+) --> .*\r?\n(.+)$/gm)) {
        const button = document.createElement("button");
        const time = document.createElement("span");
        time.textContent = label(seconds(start));
        button.type = "button";
        button.append(time, title.trim());
        button.addEventListener("click", () => {
          video.currentTime = seconds(start);
          video.play().catch(() => { });
          video.scrollIntoView({ behavior: "smooth", block: "nearest" });
        });
        const item = document.createElement("li");
        item.append(button);
        list.append(item);
        buttons.push({ start: seconds(start), button });
      }
      nav.hidden = !buttons.length;
      video.addEventListener("timeupdate", showCurrent);
      video.addEventListener("seeked", showCurrent);
    })
    .catch(() => { });   // the video works without its chapter list
});
