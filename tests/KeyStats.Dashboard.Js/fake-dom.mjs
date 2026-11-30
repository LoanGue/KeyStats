// Document factice pour les modules qui construisent des nœuds : arbre, attributs, écouteurs, focus.
// Les sélecteurs ne sont pas interprétés : querySelector rend null, querySelectorAll une liste vide.

class FakeNode {
  constructor(tag) {
    this.tag = tag;
    this.children = [];
    this.parent = null;
    this.attributes = {};
    this.listeners = {};
    this.textContent = "";
    this.hidden = false;
    this.classList = { add() {}, remove() {}, toggle() {} };
    this.style = {};
    this.dataset = {};
  }

  get isConnected() {
    let node = this;
    while (node.parent) node = node.parent;
    return node === fakeDocument.body;
  }

  append(...nodes) {
    for (const node of nodes) {
      if (typeof node !== "object") {
        // Texte : un nœud #text, pour que le texte composé reste lisible.
        const text = new FakeNode("#text");
        text.textContent = String(node);
        text.parent = this;
        this.children.push(text);
        continue;
      }
      node.parent = this;
      this.children.push(node);
    }
  }

  replaceChildren(...nodes) {
    for (const child of this.children) child.parent = null;
    this.children = [];
    this.append(...nodes);
  }

  replaceWith(node) {
    const siblings = this.parent.children;
    siblings[siblings.indexOf(this)] = node;
    node.parent = this.parent;
    this.parent = null;
  }

  contains(node) {
    for (let n = node; n; n = n.parent) if (n === this) return true;
    return false;
  }

  setAttribute(name, value) {
    this.attributes[name] = String(value);
  }

  removeAttribute(name) {
    delete this.attributes[name];
  }

  addEventListener(type, listener) {
    (this.listeners[type] ??= []).push(listener);
  }

  /** Déclenche les écouteurs de type et rend leurs promesses, pour attendre une réponse. */
  dispatch(type, event = {}) {
    const full = { preventDefault() {}, ...event };
    return Promise.all((this.listeners[type] ?? []).map((l) => l(full)));
  }

  focus() {
    fakeDocument.activeElement = this;
  }

  closest() {
    return null;
  }

  querySelector() {
    return null;
  }

  querySelectorAll() {
    return [];
  }

  /** Premier descendant dont le texte vaut text. */
  find(text) {
    for (const child of this.children) {
      if (child.textContent === text) return child;
      const found = child.find(text);
      if (found) return found;
    }
    return null;
  }

  /** Descendants dont la balise vaut tag, dans l'ordre du document. */
  all(tag) {
    return this.children.flatMap((c) => [
      ...(c.tag === tag ? [c] : []),
      ...c.all(tag),
    ]);
  }
}

const fakeDocument = {
  body: null,
  activeElement: null,
  createElement: (tag) => new FakeNode(tag),
  createElementNS: (_ns, tag) => new FakeNode(tag),
};
fakeDocument.body = new FakeNode("body");

/** Installe le document factice, vidé, avant l'import des modules testés. */
export function installDocument() {
  fakeDocument.body.replaceChildren();
  fakeDocument.activeElement = fakeDocument.body;
  globalThis.document = fakeDocument;
  return fakeDocument;
}
