import { httpClient } from "../httpClient";
import type { OutfitItemDto } from "./offersApi";

/** Значення поля `status` у відповіді PurchaseCheck (рядок з enum PurchaseCheckStatus). */
export type PurchaseCheckStatus = "Ok" | "NoClothingFound" | "UnknownType" | "UnsupportedSlot" | "WardrobeTooSmall";

export type DetectedCandidate = {
  attributeType: number;
  slot: string;
  colorMain: string;
  colorSecond: string;
  pattern: number;
  material: number;
  season: number;
  confidence: number;
  embeddingModel: string;
};

export type SimilarItem = {
  itemId: string;
  name: string;
  bigImage: string | null;
  similarity: number;
};

export type ClosedGap = {
  outfitId: string;
  bigImage: string;
  imageWidth: number | null;
  imageHeight: number | null;
  slot: string;
  box: { x1: number; y1: number; x2: number; y2: number };
  similarity: number;
};

export type CandidateOutfit = {
  items: OutfitItemDto[];
  /** Місце образу в об'єднаному списку (наявні образи + образи з кандидатом), з 1. */
  rank: number;
  outfitKey: string;
  personalMultiplier: number;
};

export type PurchaseStats = {
  enteringTop: number;
  topK: number;
  sameSlotItems: number;
  partnerSlots: string[];
};

/** Скорів (ModelScore, FinalScore) у відповіді немає навмисно: лише факти. */
export type PurchaseCheckResponse = {
  status: PurchaseCheckStatus;
  candidateItemId: string;
  detected: DetectedCandidate | null;
  duplicates: SimilarItem[];
  closesGaps: ClosedGap[];
  outfits: CandidateOutfit[];
  stats: PurchaseStats;
  warnings: string[];
  elapsedMs: number;
  scorerVersion: string;
};

export type PurchaseCheckRequest = {
  photo: Blob;
  fileName: string;
  /** Виправлення типу користувачем: бекенд бере кеш розбору фото й пропускає тип із Parse. */
  attributeType?: number;
};

export const purchaseCheckApi = {
  check: ({ photo, fileName, attributeType }: PurchaseCheckRequest, signal?: AbortSignal) => {
    const form = new FormData();
    form.append("photo", photo, fileName);
    if (attributeType != null) form.append("attributeType", String(attributeType));
    return httpClient.post<PurchaseCheckResponse>("/offers/purchase-check", form, { signal });
  },
};
