'use strict';
const tabs = [...document.querySelectorAll('[role="tab"]')];
function selectTab(tab, focus = false) {
  for (const item of tabs) {
    const active = item === tab;
    item.setAttribute('aria-selected', String(active));
    item.tabIndex = active ? 0 : -1;
    document.getElementById(item.getAttribute('aria-controls')).hidden = !active;
  }
  if (focus) tab.focus();
}
for (const tab of tabs) {
  tab.addEventListener('click', () => selectTab(tab));
  tab.addEventListener('keydown', event => {
    let index = tabs.indexOf(tab);
    if (event.key === 'ArrowRight' || event.key === 'ArrowDown') index = (index + 1) % tabs.length;
    else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') index = (index + tabs.length - 1) % tabs.length;
    else if (event.key === 'Home') index = 0;
    else if (event.key === 'End') index = tabs.length - 1;
    else return;
    event.preventDefault(); selectTab(tabs[index], true);
  });
}
document.getElementById('copy-checksum')?.addEventListener('click', async () => {
  const status = document.getElementById('copy-status');
  const english = document.documentElement.lang === 'en';
  try {
    await navigator.clipboard.writeText(document.getElementById('checksum').textContent);
    status.textContent = english ? 'SHA256 copied.' : 'Đã sao chép SHA256.';
  } catch {
    status.textContent = english ? 'Clipboard access is unavailable. Select the checksum above or download SHA256SUMS.' : 'Trình duyệt chưa cho phép sao chép. Hãy chọn mã phía trên hoặc tải SHA256SUMS.';
  }
});

// Explicit language links work without JS; preserve the current section when present.
for (const link of document.querySelectorAll('[data-language]')) {
  link.addEventListener('click', () => { link.hash = location.hash; });
}
function revealTopic() {
  const target = document.getElementById(location.hash.slice(1));
  if (target?.matches('details.guide-topic')) target.open = true;
}
revealTopic();
addEventListener('hashchange', revealTopic);

const tour = document.getElementById('app-tour');
const videoStatus = document.getElementById('video-status');
if (tour) {
  const english = document.documentElement.lang === 'en';
  tour.addEventListener('error', () => {
    if (videoStatus) videoStatus.textContent = english ? 'Video could not load. The full step-by-step guide remains available below.' : 'Không tải được video. Hướng dẫn đầy đủ từng bước vẫn có ở bên dưới.';
  });
  for (const button of document.querySelectorAll('[data-seek]')) {
    button.addEventListener('click', async () => {
      const seek = () => { tour.currentTime = Number(button.dataset.seek); };
      if (tour.readyState === 0) {
        tour.addEventListener('loadedmetadata', seek, { once: true });
        tour.load();
      } else seek();
      try {
        await tour.play();
        tour.scrollIntoView({ block: 'center', behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth' });
        if (videoStatus) videoStatus.textContent = '';
      } catch {
        if (videoStatus) videoStatus.textContent = english ? 'Use Play in the video controls to continue.' : 'Bấm Phát trong khung video để tiếp tục.';
      }
    });
  }
}
