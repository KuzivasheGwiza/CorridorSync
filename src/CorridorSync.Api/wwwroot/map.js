import { corridors } from './data.js';

// Schematic routes on a cropped Natural Earth basemap. Positions are not GPS telemetry.
const routes = {
  'ZA-ZW-BBG': ['M624 430 Q710 373 715 292 Q747 208 758 139', 715, 292, 742, 211],
  'ZA-BW-TLK': ['M624 430 Q572 430 529 375', 529, 375, 578, 420],
  'ZA-ZM-KAZ': ['M624 430 Q626 337 583 265 Q537 200 495 137 Q550 66 635 57', 495, 137, 573, 249],
};
const towns = [
  ['Windhoek', 152, 304],
  ['Maun', 372, 214],
  ['Bulawayo', 654, 218],
  ['Beira', 932, 209],
  ['Maputo', 825, 449],
  ['Upington', 327, 497],
  ['Inhambane', 957, 349],
  ['Rundu', 259, 144],
  ['Mongu', 399, 47],
  ['Tete', 874, 84],
];
const countries = [
  ['NAMIBIA', 175, 235],
  ['BOTSWANA', 392, 302],
  ['ZIMBABWE', 650, 165],
  ['SOUTH AFRICA', 444, 472],
  ['ZAMBIA', 510, 30],
  ['MOZAMBIQUE', 961, 251],
];
const at = (x, y) => `left:${x / 12}%;top:${y / 5.2}%`;
export function mapPanel(icon, filter, large = false) {
  const stage = `<div class="map" ${large ? '' : 'id="map"'} aria-label="Southern African trade corridors">
    <div class="plane"></div>
    <div class="zoom"><button title="Zoom in" aria-label="Zoom in" data-zoom="1">${icon('plus', 17)}</button>
    <button title="Zoom out" aria-label="Zoom out" data-zoom="-1">${icon('minus', 17)}</button></div>
    <a class="credit" href="https://www.naturalearthdata.com/" target="_blank" rel="noopener">Natural Earth</a>
  </div>`;
  return large
    ? stage
    : `<section class="mapCard"><div class="sectionHead"><h2>Corridor map</h2><div class="actions">${filter}<button class="secondary square" data-action="expand" aria-label="Expand map">${icon('maximize-2', 16)}</button></div></div>${stage}</section>`;
}
export function mountMap(map, selected, open, icon, demo) {
  map.classList.toggle('local', !demo);
  const plane = map.querySelector('.plane');
  const active = Object.entries(routes).filter(([key]) => !selected || selected === key);
  const paths = active
    .map(
      ([key, [d]]) =>
        `<path d="${d}" stroke="white" stroke-width="7"/><path d="${d}" stroke="${corridors[key].color}" stroke-width="3.5"/>`,
    )
    .join('');
  plane.innerHTML = `
    <svg class="paths" viewBox="0 0 1200 520" preserveAspectRatio="none" fill="none">${paths}</svg>
    ${towns.map(([name, x, y]) => `<span class="town" style="${at(x, y)}">${name}</span>`).join('')}
    ${countries.map(([name, x, y]) => `<span class="country" data-name="${name}" style="${at(x, y)}">${name}</span>`).join('')}
    ${[
      ['Johannesburg', 624, 430],
      ['Harare', 758, 139, 'ZA-ZW-BBG'],
      ['Lusaka', 635, 57, 'ZA-ZM-KAZ'],
    ]
      .filter(([, , , k]) => !k || !selected || selected === k)
      .map(([name, x, y]) => `<span class="hub" style="${at(x, y)}"><b>${name}</b></span>`)
      .join('')}
    ${active
      .map(([key, [, x, y, tx, ty]]) => {
        const c = corridors[key],
          props = `data-border="${key}" aria-label="View ${c.border} corridor"`;
        return `<button class="marker ${c.code}" ${props} style="${at(x, y)};--route:${c.color}"><b>${c.border}</b></button>
        <button class="vehicle" ${props} style="${at(tx, ty)};--route:${c.color}">${icon('truck', 17)}</button>`;
      })
      .join('')}`;
  let zoom = 1,
    x = 0,
    y = 0,
    drag;
  const update = () => {
    const dx = (plane.offsetWidth * zoom - map.clientWidth) / 2,
      dy = (plane.offsetHeight * zoom - map.clientHeight) / 2;
    x = Math.max(-dx, Math.min(dx, x));
    y = Math.max(-dy, Math.min(dy, y));
    plane.style.transform = `translate(-50%,-50%) translate(${x}px,${y}px) scale(${zoom})`;
    plane.style.setProperty('--inverse', 1 / zoom);
    map.querySelector('[data-zoom="-1"]').disabled = zoom <= 1;
    map.querySelector('[data-zoom="1"]').disabled = zoom >= 2.5;
  };
  map.onclick = (e) => {
    const btn = e.target.closest('button');
    if (btn?.dataset.border) open(btn.dataset.border);
    if (btn?.dataset.zoom) {
      zoom += Number(btn.dataset.zoom) * 0.5;
      update();
    }
  };
  map.onpointerdown = (e) => {
    if (e.target.closest('button,a')) return;
    map.setPointerCapture(e.pointerId);
    drag = [e.clientX - x, e.clientY - y];
  };
  map.onpointermove = (e) => {
    if (drag) {
      x = e.clientX - drag[0];
      y = e.clientY - drag[1];
      update();
    }
  };
  map.onlostpointercapture = () => {
    drag = null;
  };
  update();
}
