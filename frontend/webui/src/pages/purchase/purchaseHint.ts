import type { OutfitSlot } from "@/api/offers/offersApi";

/** Підказка з порад FR-5: яку річ шукає користувач. Передається через `navigate(..., { state: { hint } })`. */
export type PurchaseHint = {
  /** Слот відсутньої речі. */
  slot: OutfitSlot;
  attributeType: number;
  colorMain: string;
};
