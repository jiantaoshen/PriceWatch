// The walkthroughs and editable demo products start with the same fictional listings.
export const catalog = {
  lamp: { id: "lamp", name: "Pivot Desk Lamp", store: "formfield", target: 450 },
  coffee: { id: "coffee", name: "House Blend Coffee", store: "harborgrocer", target: 120, quantity: 0.5, unit: "kg" },
  keyboard: { id: "keyboard", name: "Studio Mechanical Keyboard", store: "metrotech", target: 900 },
  monitor: { id: "monitor", name: "27-inch Studio Monitor", store: "metrotech", target: 2400 },
  headphones: { id: "headphones", name: "Aero Wireless Headphones", store: "northline", target: 1299 },
  scale: { id: "scale", name: "Digital Kitchen Scale", store: "formfield", target: 180 },
};

export function productUrl({ store, id }: { store: string; id: string }) {
  return `https://${store}.example/products/${id}`;
}
