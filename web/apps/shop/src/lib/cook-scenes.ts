/**
 * The cartoons on the order tracking page: the kitchen, the bag, the rider. Drawn once here and used by both the website
 * (cook-cartoon.tsx) and the customer phone app (customer-app/src/components/cook-cartoon.tsx), so they always match.
 *
 * A scene is a stack of layers on a 320 x 180 sheet. A layer is plain SVG, and may have a motion that repeats for ever.
 * Its first moment is also what people see who have turned motion off, so it has to look right standing still.
 * They are drawings, not a live picture: they show the stage the order is at, never what one kitchen is doing this second.
 */
export type Motion = {
  /** How long one round takes, in milliseconds. */
  ms: number;
  /** Key moments from 0 to 1, and the value of each thing at those moments. */
  t: number[]; x?: number[]; y?: number[]; turn?: number[]; size?: number[]; fade?: number[];
  /** The point it turns and grows around. */
  at?: [number, number];
};
export type Layer = { svg: string; motion?: Motion };
export type SceneName = "received" | "chop" | "toss" | "steam" | "packed" | "onway" | "ready" | "enjoy";

export const SHEET = { width: 320, height: 180 };
/** Stands for the restaurant's main colour, so the apron and the scooter match its theme. */
export const BRAND = "{brand}";
export const paint = (svg: string, brand: string) => svg.split(BRAND).join(brand);

const INK = "#3b2418", SKIN = "#d99a6c", CREAM = "#fff8ef", GREEN = "#2f9e5b", LEAF = "#7cc576", WOOD = "#c98b54", STEEL = "#aab4bd";
const line = `stroke="${INK}" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"`;

const still = (svg: string): Layer => ({ svg });
const move = (svg: string, motion: Motion): Layer => ({ svg, motion });

const wall = (more = "") => still(`<rect width="320" height="180" rx="16" fill="#fde7d3"/><circle cx="160" cy="92" r="82" fill="#fbd7b8"/>${more}`);
const shelf = `<path d="M20 50h62" ${line}/><path d="M28 50V34h12v16z" fill="${LEAF}" ${line}/><path d="M48 50V28h12v22z" fill="#f7c948" ${line}/><circle cx="72" cy="43" r="7" fill="#e4572e" ${line}/>`;
const hooks = `<path d="M236 34h64" ${line}/><path d="M250 34v14M274 34v12" ${line}/><circle cx="250" cy="56" r="9" fill="${STEEL}" ${line}/><path d="M268 46h12v14a6 6 0 0 1-12 0z" fill="${WOOD}" ${line}/>`;
const counter = `<path d="M0 140h320v24a16 16 0 0 1-16 16H16a16 16 0 0 1-16-16z" fill="${WOOD}"/><path d="M0 140h320" ${line}/><path d="M24 158h60M130 164h70M240 156h50" stroke="#a96f3d" stroke-width="3" stroke-linecap="round"/>`;

/** The cook from the waist up. x is the middle, and the feet of the drawing are at y 146, behind the counter. */
const cook = (x: number, mouth = "smile") => `<g transform="translate(${x} 146)">
<path d="M-36 0v-22q0-26 36-26t36 26V0z" fill="#fff" ${line}/><path d="M-20 0v-26q0-6 6-6h28q6 0 6 6V0z" fill="${BRAND}" ${line}/><path d="M-13-32l-5-13M13-32l5-13" ${line}/>
<path d="M-15-49q15 10 30 0l-3 9q-12 6-24 0z" fill="${GREEN}" ${line}/>
<circle cx="-24" cy="-72" r="6" fill="${SKIN}" ${line}/><circle cx="24" cy="-72" r="6" fill="${SKIN}" ${line}/><ellipse cx="0" cy="-73" rx="25" ry="24" fill="${SKIN}" ${line}/>
<path d="M-24-80q24-12 48 0v-8h-48z" fill="${INK}"/>
<path d="M-23-90q-15-3-13-17t18-12q4-13 18-13t18 13q16-2 18 12t-13 17z" fill="#fff" ${line}/><path d="M-23-91h46v9q-23-7-46 0z" fill="${BRAND}" ${line}/>
<circle cx="-15" cy="-65" r="4" fill="#ef8a6b" opacity=".6"/><circle cx="15" cy="-65" r="4" fill="#ef8a6b" opacity=".6"/>
${mouth === "open" ? `<path d="M-8-63q8 13 16 0z" fill="#8c2f1b" ${line}/>` : `<path d="M-8-63q8 8 16 0" fill="none" ${line}/>`}</g>`;
const eyes = (x: number, y = 73): Layer => move(`<g transform="translate(${x} 146)" fill="${INK}"><circle cx="-9" cy="-${y}" r="3.2"/><circle cx="9" cy="-${y}" r="3.2"/></g>`,
  { ms: 3600, t: [0, 0.9, 0.95, 1], fade: [1, 1, 0, 1] });
/** A curl of steam that rises and fades. */
const puff = (x: number, y: number, ms: number, from = 0): Layer => {
  return move(`<path d="M${x} ${y}q-7-7 0-14t0-14" fill="none" stroke="#fff" stroke-width="5" stroke-linecap="round"/>`,
    { ms, t: [0, 0.2, 0.7, 1], y: [from, from - 6, from - 22, from - 32], fade: [0.75, 0.95, 0.5, 0] });
};
const flame = (x: number, y: number, ms: number): Layer => move(
  `<path d="M${x} ${y}q-10-7-4-17q3 4 4-5q9 7 7 14q-1 6-7 8z" fill="#f7931e"/><path d="M${x} ${y}q-4-4-1-9q5 4 1 9z" fill="#ffe08a"/>`,
  { ms, t: [0, 0.3, 0.6, 1], size: [1, 1.22, 0.9, 1], at: [x, y] });
const stove = (x: number, y = 132) => `<path d="M${x - 40} ${y + 12}h80l-5-9h-70z" fill="#5b6670" ${line}/><path d="M${x - 24} ${y + 3}v-6M${x + 24} ${y + 3}v-6" ${line}/>`;
/** Food thrown up from the pan and caught again. */
const thrown = (svg: string, height: number, drift: number, spin: number, at: [number, number], ms = 1400): Layer =>
  move(svg, { ms, t: [0, 0.15, 0.5, 0.85, 1], y: [0, 0, -height, 0, 0], x: [0, 0, drift, 0, 0], turn: [0, 0, spin / 2, spin, spin], at });
const momo = (x: number, y: number) => `<path d="M${x - 13} ${y}q0-14 13-15q13 1 13 15q-13 6-26 0z" fill="${CREAM}" ${line}/><path d="M${x - 5} ${y - 10}l5-5 5 5M${x} ${y - 15}v6" fill="none" stroke="${INK}" stroke-width="2" stroke-linecap="round"/>`;
const leafy = (x: number, y: number) => `<path d="M${x} ${y}q-8-10 2-16q8 8-2 16z" fill="${LEAF}" stroke="${INK}" stroke-width="2"/>`;

/** The paper bag, its bottom at y. */
const bag = (x: number, y: number) => `<path d="M${x - 30} ${y - 58}h60l4 58h-68z" fill="#e8b57c" ${line}/><path d="M${x - 30} ${y - 58}l5 8 6-8 6 8 6-8 7 8 7-8 6 8 6-8 6 8 5-8" fill="#d79d60" ${line}/><circle cx="${x}" cy="${y - 25}" r="13" fill="${BRAND}" ${line}/><path d="M${x} ${y - 17}v-14m0 5q-6 0-7-6 6 0 7 6zm0 6q6 0 7-6-6 0-7 6z" fill="#fff" stroke="#fff" stroke-width="2" stroke-linejoin="round"/>`;

const cloud = (x: number, y: number) => `<path d="M${x} ${y}q-11 0-11-9t12-9q3-11 15-9t12 11q11 0 11 8t-9 8z" fill="#fff"/>`;

export const SCENES: Record<SceneName, Layer[]> = {
  // The cook reads the order that has just come in.
  received: [
    wall(shelf + hooks), still(cook(150)), eyes(150, 71), still(counter),
    move(`<path d="M196 72h44v58l-6-5-5 5-6-5-5 5-6-5-5 5-6-5-5 5z" fill="#fff" ${line}/><path d="M205 84h26M205 95h26M205 106h16" ${line} stroke-width="2.5"/><path d="M183 122q3-13 15-13l5 6-9 13z" fill="${SKIN}" ${line}/><path d="M172 142q2-16 14-22l9 9q-8 5-8 13z" fill="#fff" ${line}/>`,
      { ms: 2400, t: [0, 0.25, 0.5, 0.75, 1], turn: [0, -4, 0, 3, 0], at: [180, 140] }),
    move(`<path d="M48 140q0-22 22-22t22 22z" fill="#f7c948" ${line}/><path d="M70 118v-6" ${line}/><path d="M42 140h56" ${line}/>`, { ms: 2400, t: [0, 0.05, 0.1, 0.15, 0.2, 1], turn: [0, -7, 7, -5, 0, 0], at: [70, 140] }),
    move(`<path d="M38 114l-9-6M46 103l-6-9M102 114l9-6M94 103l6-9" ${line}/>`, { ms: 2400, t: [0, 0.03, 0.22, 0.32, 1], fade: [1, 1, 1, 0, 0] }),
  ],
  // Vegetables on the board.
  chop: [
    wall(shelf + hooks), still(cook(150)), eyes(150, 70), still(counter),
    still(`<path d="M96 143h132l8 13H88z" fill="#e6b07a" ${line}/><path d="M66 142q-18-1-17-17 9-2 14 6 0-12 11-14 6 11-2 18 9-2 11 5-6 5-17 2z" fill="${LEAF}" ${line}/>`),
    still(`<path d="M112 146q-2-16 16-16h26v17h-28q-10 5-14-1z" fill="#f08a2c" ${line}/><path d="M113 137q-11-1-15-8M112 141q-10 2-17-1" fill="none" stroke="${GREEN}" stroke-width="4" stroke-linecap="round"/><path d="M128 131v7M140 131v6" stroke="${INK}" stroke-width="2" stroke-linecap="round"/><path d="M116 121q2-9 13-9 11 1 13 10-1 9-12 10-12 0-14-11z" fill="${SKIN}" ${line}/>`),
    ...[[164, 700], [178, 700], [192, 1400]].map(([x, ms], i) => move(`<ellipse cx="${x}" cy="141" rx="6" ry="8" fill="#f7a04b" stroke="${INK}" stroke-width="2.5"/>`, { ms, t: [0, 0.45, 0.65, 0.85, 1], y: [0, 0, -7 - i * 3, 0, 0], turn: [0, 0, 14, 0, 0], at: [x, 141] })),
    move(`<path d="M155 145v-22h44q-1 17-15 20z" fill="#e3e9ee" ${line}/><path d="M199 120h24v9h-24z" fill="${INK}" ${line}/><path d="M203 116q9-6 18 0l2 15q-10 7-20 0z" fill="${SKIN}" ${line}/>`,
      { ms: 700, t: [0, 0.45, 0.6, 1], turn: [0, 17, 0, 0], at: [155, 145] }),
  ],
  // The pan over the fire.
  toss: [
    wall(`<g transform="translate(218 0)">${shelf}</g>`), still(cook(112, "open")), eyes(112, 78), still(counter), still(stove(214)),
    flame(200, 131, 520), flame(214, 131, 430), flame(228, 131, 610),
    thrown(leafy(196, 104), 52, -8, 360, [196, 96]), thrown(`<circle cx="210" cy="98" r="7" fill="#e4572e" stroke="${INK}" stroke-width="2.5"/>`, 70, 2, 360, [210, 98]),
    thrown(`<path d="M219 94h12v11h-12z" fill="#f7c948" stroke="${INK}" stroke-width="2.5" stroke-linejoin="round"/>`, 58, 10, -360, [225, 99]), thrown(leafy(238, 105), 44, 12, -360, [238, 97]),
    move(`<path d="M140 109h42" stroke="${INK}" stroke-width="9" stroke-linecap="round"/><path d="M178 102h74q-3 21-21 21h-32q-18 0-21-21z" fill="#56616b" ${line}/><path d="M186 110q3 7 9 8" fill="none" stroke="#8b98a3" stroke-width="3" stroke-linecap="round"/><path d="M134 104q8-7 17 0v11q-9 6-17 0z" fill="${SKIN}" ${line}/><path d="M118 128q3-18 17-24l5 14q-8 4-8 13z" fill="#fff" ${line}/>`,
      { ms: 1400, t: [0, 0.1, 0.22, 0.8, 0.9, 1], turn: [0, 5, -9, 0, 3, 0], at: [140, 112] }),
  ],
  // Momo in the steamer.
  steam: [
    wall(), still(cook(98)), eyes(98, 74), still(counter), still(stove(210)), flame(198, 131, 480), flame(212, 131, 560), flame(224, 131, 430),
    puff(176, 60, 2600), puff(210, 52, 2100, 4), puff(244, 60, 2900, -3),
    move(momo(188, 82) + momo(214, 82) + momo(238, 82), { ms: 1300, t: [0, 0.3, 0.5, 0.7, 1], y: [0, 0, -4, 0, 0] }),
    still(`<path d="M166 82h88v21h-88z" fill="${STEEL}" ${line}/><path d="M162 103h96v22h-96z" fill="#c3ccd3" ${line}/><path d="M176 93h.1M190 93h.1M204 93h.1M218 93h.1M232 93h.1M245 93h.1" ${line} stroke-width="4"/><path d="M162 111h-9M258 111h9" ${line}/>`),
    move(`<path d="M168 58q6-20 42-20t42 20z" fill="#dfe5ea" ${line}/><circle cx="210" cy="33" r="5" fill="${INK}"/><path d="M164 58h92" ${line}/>`, { ms: 2600, t: [0, 0.2, 0.5, 0.8, 1], y: [0, -5, -2, -6, 0], turn: [0, -4, 0, 4, 0], at: [210, 58] }),
    move(`<path d="M124 128q2-20 22-25l5 12q-10 4-11 15z" fill="#fff" ${line}/><path d="M145 101q9-3 12 4 0 9-9 11z" fill="${SKIN}" ${line}/>`, { ms: 2600, t: [0, 0.5, 1], turn: [0, -5, 0], at: [130, 130] }),
  ],
  // Packed: the box goes into the bag.
  packed: [
    wall(hooks), still(cook(92)), eyes(92, 71), still(counter),
    move(`<path d="M182 66h52l-5 26h-42z" fill="#fff" ${line}/><path d="M178 58h60v9h-60z" fill="${GREEN}" ${line}/>`, { ms: 3200, t: [0, 0.15, 0.4, 0.85, 0.95, 1], y: [0, 0, 36, 36, 0, 0], fade: [1, 1, 1, 0, 0, 1] }),
    move(bag(208, 146), { ms: 3200, t: [0, 0.38, 0.45, 0.55, 1], size: [1, 1, 1.05, 1, 1], at: [208, 146] }),
    move(`<path d="M262 78l3 8 8 3-8 3-3 8-3-8-8-3 8-3z" fill="#f7c948" ${line} stroke-width="2"/>`, { ms: 3200, t: [0, 0.4, 0.5, 0.8, 1], size: [1, 1, 1.35, 1, 1], turn: [0, 0, 45, 90, 90], at: [262, 89] }),
  ],
  // The rider on the road. Hills and marks run past; the scooter only bounces.
  onway: [
    still(`<rect width="320" height="180" rx="16" fill="#d9eef7"/><path d="M0 120l52-56 30 30 44-58 58 66 38-36 98 74v24H0z" fill="#b9d7e6"/><path d="M126 36l-14 18 9-3 6 7 7-6 9 4zM52 64l-11 12 8-2 5 5 6-5 5 2z" fill="#fff"/><path d="M0 128q80-26 160-6t160-8v30H0z" fill="${LEAF}"/><path d="M0 140h320v24a16 16 0 0 1-16 16H16a16 16 0 0 1-16-16z" fill="#6b7280"/>`),
    move(cloud(60, 40), { ms: 14000, t: [0, 0.45, 0.46, 0.47, 1], x: [0, -110, -110, 290, 0], fade: [1, 1, 0, 1, 1] }),
    move(cloud(230, 30), { ms: 18000, t: [0, 0.8, 0.81, 0.82, 1], x: [0, -280, -280, 80, 0], fade: [1, 1, 0, 1, 1] }),
    move(`<path d="M14 162h36M94 162h36M174 162h36M254 162h36M334 162h36" stroke="#fff" stroke-width="5" stroke-linecap="round"/>`, { ms: 700, t: [0, 1], x: [0, -80] }),
    move(`<path d="M58 96H34M66 112H26M58 128H40" stroke="#fff" stroke-width="4" stroke-linecap="round"/>`, { ms: 700, t: [0, 0.5, 1], x: [0, -10, 0], fade: [1, 0.3, 1] }),
    move(`<path d="M90 70h40v36H90z" fill="${BRAND}" ${line}/><path d="M90 82h40" ${line}/><path d="M104 94h12" stroke="#fff" stroke-width="4" stroke-linecap="round"/>
<path d="M84 136q0-26 26-28h32q8 0 10 14h22l-8-46h-12" fill="none" ${line} stroke-width="6"/><path d="M82 136q2-28 30-28h32q6 2 8 18h24q4 0 3 10z" fill="${BRAND}" ${line}/><path d="M112 106h38" stroke="${INK}" stroke-width="7" stroke-linecap="round"/><path d="M168 80l10 46" stroke="${INK}" stroke-width="8" stroke-linecap="round"/><path d="M172 92q12 2 12 14l-8 2z" fill="#f7c948" ${line}/>
<path d="M136 104q18-2 20 8l-3 18h12" fill="none" stroke="${INK}" stroke-width="13" stroke-linecap="round" stroke-linejoin="round"/><path d="M136 104q18-2 20 8l-3 18h12" fill="none" stroke="#3f6f9f" stroke-width="8" stroke-linecap="round" stroke-linejoin="round"/>
<path d="M122 104q-3-34 14-38 15 1 16 20l-4 18z" fill="${GREEN}" ${line}/><path d="M140 76q12 12 26 5" fill="none" stroke="${INK}" stroke-width="12" stroke-linecap="round"/><path d="M140 76q12 12 26 5" fill="none" stroke="${GREEN}" stroke-width="7" stroke-linecap="round"/><circle cx="167" cy="80" r="5" fill="${SKIN}" ${line}/>
<circle cx="144" cy="49" r="17" fill="${SKIN}" ${line}/><path d="M125 50q-2-23 20-23 18 1 18 17l-19 1q-1 10-8 13-9-1-11-8z" fill="${BRAND}" ${line}/><circle cx="154" cy="51" r="2.6" fill="${INK}"/><path d="M149 58q5 4 9-1" fill="none" ${line} stroke-width="2.5"/>`,
      { ms: 600, t: [0, 0.3, 0.6, 1], y: [0, -3, 1, 0], turn: [0, -0.8, 0.4, 0], at: [130, 136] }),
    ...[98, 176].flatMap(x => [move(`<circle cx="${x}" cy="138" r="15" fill="${INK}"/><circle cx="${x}" cy="138" r="7" fill="#d5dbe0"/><path d="M${x} 131v14M${x - 7} 138h14" stroke="${INK}" stroke-width="2"/>`, { ms: 500, t: [0, 1], turn: [0, 360], at: [x, 138] })]),
    still(`<path d="M268 140v-46" ${line} stroke-width="4"/><path d="M268 66q-17 0-17 16 0 11 17 26 17-15 17-26 0-16-17-16z" fill="#e4572e" ${line}/><path d="M260 84l8-8 8 8v8h-16z" fill="#fff"/>`),
  ],
  // Ready at the counter: the bell rings.
  ready: [
    wall(hooks), still(cook(96, "open")), eyes(96, 75), still(counter), still(bag(184, 146)),
    move(`<path d="M246 142q0-22 22-22t22 22z" fill="#f7c948" ${line}/><path d="M268 120v-7" ${line}/><path d="M240 143h56" ${line}/>`, { ms: 1800, t: [0, 0.08, 0.16, 0.24, 0.32, 1], turn: [0, -7, 7, -5, 0, 0], at: [268, 143] }),
    move(`<path d="M240 112l-8-6M249 102l-5-9M296 112l8-6M287 102l5-9" ${line}/>`, { ms: 1800, t: [0, 0.05, 0.35, 0.5, 1], fade: [1, 1, 1, 0, 0] }),
    puff(172, 80, 2400), puff(196, 78, 2900, 2),
    move(`<path d="M128 114q14 2 20-10" fill="none" stroke="${INK}" stroke-width="15" stroke-linecap="round"/><path d="M128 114q14 2 20-10" fill="none" stroke="#fff" stroke-width="10" stroke-linecap="round"/><circle cx="150" cy="97" r="8" fill="${SKIN}" ${line}/>`, { ms: 1800, t: [0, 0.25, 0.5, 0.75, 1], turn: [0, -14, 0, -14, 0], at: [128, 114] }),
  ],
  // A happy plate of dal bhat.
  enjoy: [
    wall(), still(counter),
    still(`<ellipse cx="160" cy="132" rx="92" ry="22" fill="#e3e9ee" ${line}/><ellipse cx="160" cy="128" rx="74" ry="15" fill="#c3ccd3"/>`),
    move(`<path d="M118 126q2-46 42-46t42 46q-42 12-84 0z" fill="#fff" ${line}/><circle cx="147" cy="106" r="3.5" fill="${INK}"/><circle cx="173" cy="106" r="3.5" fill="${INK}"/><path d="M150 113q10 11 20 0z" fill="#8c2f1b" ${line}/><circle cx="138" cy="113" r="4.5" fill="#ef8a6b" opacity=".6"/><circle cx="182" cy="113" r="4.5" fill="#ef8a6b" opacity=".6"/><path d="M160 80q-10-13 3-20 9 11-3 20z" fill="${LEAF}" ${line}/>`,
      { ms: 1500, t: [0, 0.3, 0.6, 1], size: [1, 1.04, 0.98, 1], at: [160, 128] }),
    still(`<path d="M78 118h40q0 20-20 20t-20-20z" fill="${STEEL}" ${line}/><ellipse cx="98" cy="118" rx="20" ry="6" fill="#f2b632" ${line}/><path d="M202 120h40q0 19-20 19t-20-19z" fill="${STEEL}" ${line}/><ellipse cx="222" cy="120" rx="20" ry="6" fill="${GREEN}" ${line}/>`),
    puff(98, 106, 2500), puff(222, 108, 2900, 2),
    ...[[64, 70, 2600], [252, 62, 3100]].map(([x, y, ms]) => move(`<path d="M${x} ${y}q-13-9-8-17 6-5 8 2 3-7 9-2 4 8-9 17z" fill="#e4572e" ${line} stroke-width="2.5"/>`, { ms, t: [0, 0.5, 1], y: [0, -9, 0], size: [1, 1.15, 1], at: [x, y - 9] })),
  ],
};

/** The cartoons for a step of the order, by the server's step label. Cooking has three, shown in turn. */
const FOR_STEP: Record<string, SceneName[]> = {
  "Order received": ["received"], "Cooking": ["chop", "toss", "steam"], "Packed, waiting for the rider": ["packed"], "On the way": ["onway"], "Ready to collect": ["ready"],
};
/** How long each cooking cartoon stays. */
export const TURN_MS = 5600;

/** What to show for an order. Nothing while it waits for payment, or when it was cancelled or couldn't be delivered. */
export function scenesFor(o: { status: string; step: number; steps: { label: string; at: string | null }[]; delivery: { status: string } | null }): SceneName[] {
  if (o.status === "Cancelled" || o.status === "AwaitingPayment" || o.delivery?.status === "Failed") return [];
  if (o.steps[o.steps.length - 1]?.at) return ["enjoy"];
  return FOR_STEP[o.steps[o.step]?.label] ?? [];
}

export type Frame = { t: number; x: number; y: number; turn: number; size: number; fade: number };
const EXTRA = 4;
/** A motion as moments with straight lines between them, which is all the phone can draw. Gestures get a soft start and stop. */
export function frames(m: Motion): Frame[] {
  const soft = m.t.length > 2;
  const out: Frame[] = [];
  const at = (v: number[] | undefined, k: number, q: number, rest: number) => v ? Math.round((v[k] + (v[k + 1] - v[k]) * q) * 1000) / 1000 : rest;
  for (let k = 0; k < m.t.length - 1; k++) {
    // The last moment of a stretch is the first of the next one.
    const last = k === m.t.length - 2 ? 1 : 0;
    for (let i = 0; i < EXTRA + last; i++) {
      const p = i / EXTRA, q = soft ? p * p * (3 - 2 * p) : p;
      out.push({ t: Math.round((m.t[k] + (m.t[k + 1] - m.t[k]) * p) * 100000) / 100000, x: at(m.x, k, q, 0), y: at(m.y, k, q, 0), turn: at(m.turn, k, q, 0), size: at(m.size, k, q, 1), fade: at(m.fade, k, q, 1) });
    }
  }
  return out;
}
