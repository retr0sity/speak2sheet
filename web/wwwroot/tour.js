// Lets new users try the page with invented students: say a name, say the grade, take it back.
// The steps follow what was understood, and every one of them can also be passed without speaking.
const $ = (id) => document.getElementById(id);
const NAME = 1, GRADE = 2, UNDO = 3, LAST = 4;
const PRAISE = 1300, GAP = 16, EDGE = 12, BELOW_TABLE = 330; // the card leaves the students visible

export class Tour {
  step = 0; // 0 when it is not running
  #page; #praise;

  /** @param page what the tour needs of the page, see app.js */
  constructor(page) {
    this.#page = page;
    $("tourSkip").onclick = () => this.end();
    $("tourNext").onclick = () => this.#next();
    $("tourFinish").onclick = () => this.end(true);
    addEventListener("keydown", (event) => { if (event.key === "Escape" && this.step) this.end(); });
  }

  /** Whether speech and the Space key are not meant for grading at the moment. */
  get isBusy() { return this.step === LAST; }

  start() {
    $("tour").hidden = false;
    this.#show(NAME);
    const follow = () => {
      if (!this.step) return;
      this.#place();
      requestAnimationFrame(follow);
    };
    follow();
  }

  end(isFinished = false) {
    clearTimeout(this.#praise);
    this.#praise = undefined;
    this.step = 0;
    $("tour").hidden = true;
    for (const part of document.querySelectorAll("[inert]")) part.inert = false;
    this.#page.onEnd(isFinished);
  }

  /** Does what the step asks for, as if it had been said. */
  #next() {
    const from = this.step;
    if (!this.#praise) { // has not been said already
      if (from < UNDO && !this.#page.hasStudent()) this.#page.pick();
      if (from > NAME) this.#page.hear(this.#page.words()[from - 1]);
    }
    this.#show(from + 1);
  }

  /** After something that was said was carried out. */
  onCarried(kind) {
    if (!this.step || this.#praise) return;
    const next = this.step < UNDO && kind === "Graded" ? UNDO // perhaps name and grade at once
      : this.step === NAME && kind === "Selected" ? GRADE
      : this.step === UNDO && kind === "Undo" ? LAST : 0;
    if (!next) return;
    this.#praise = setTimeout(() => this.#show(next), PRAISE);
    this.update();
  }

  #show(step) {
    clearTimeout(this.#praise);
    this.#praise = undefined;
    this.step = step;
    const isLast = step === LAST;
    if (isLast) this.#page.stopListening();
    for (const part of document.querySelectorAll(isLast ? "header, main" : "header, .card")) part.inert = true;
    $("tourWords").hidden = $("tourSkip").hidden = $("tourNext").hidden = isLast;
    $("tourPlaces").hidden = $("tourFinish").hidden = !isLast;
    this.update();
    this.#place();
    $("tourCard").focus({ preventScroll: true }); // so that it is read out, and Space does not press a button
  }

  update() {
    if (!this.step) return;
    const { text, info, words, finishText } = this.#page;
    $("tourStep").textContent = text("tour_step", this.step, LAST);
    $("tourTitle").textContent = text("tour_title_" + this.step);
    $("tourText").textContent = info(this.step);
    $("tourFinish").textContent = finishText();
    if (this.step < LAST) $("tourWords").textContent = this.#praise ? text("tour_good") : `“${words()[this.step - 1]}”`;
  }

  /** Puts the light around what the step is about, and the card beside it. */
  #place() {
    const size = Number(getComputedStyle(document.documentElement).getPropertyValue("--size")) || 1;
    const isLast = this.step === LAST, margin = isLast ? 7 : 3;
    const box = (rect) => ({ left: rect.left / size, top: rect.top / size, right: rect.right / size, bottom: rect.bottom / size });
    const parts = (isLast ? [...document.querySelectorAll("header .button")] : [document.querySelector(".voice")]).map((part) => box(part.getBoundingClientRect()));
    const left = Math.min(...parts.map((part) => part.left)) - margin, right = Math.max(...parts.map((part) => part.right)) + margin;
    const top = Math.min(...parts.map((part) => part.top)) - margin, bottom = Math.max(...parts.map((part) => part.bottom)) + margin;
    const put = (element, values) => { for (const [name, value] of Object.entries(values)) element.style[name] = `${value}px`; };
    put($("tourSpot"), { left, top, width: right - left, height: bottom - top });

    const card = box($("tourCard").getBoundingClientRect()), cardWidth = card.right - card.left, cardHeight = card.bottom - card.top;
    const width = innerWidth / size, height = innerHeight / size, isNarrow = document.documentElement.classList.contains("narrow");
    const x = isLast ? right - cardWidth : isNarrow ? (width - cardWidth) / 2 : left - GAP - cardWidth;
    const y = isLast || isNarrow ? bottom + GAP : BELOW_TABLE;
    put($("tourCard"), { left: Math.max(EDGE, Math.min(x, width - cardWidth - EDGE)), top: Math.max(EDGE, Math.min(y, height - cardHeight - EDGE)) });
  }
}
