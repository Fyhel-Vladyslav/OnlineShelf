import { httpClient } from "../httpClient";

// --- «Спробую» ---

export type TryShownItem = {
  itemId: string;
  name: string;
  slot: string;
  colorMain: string;
  colorSecond: string;
  pattern: number;
  isVirtual: boolean;
};

export type TryShownOutfit = {
  outfitKey: string;
  position: number; // 1-based, у порядку показу
  finalScore: number;
  personalMultiplier: number;
  modelScore?: number;
  items: TryShownItem[];
};

/** Знімок усього показаного набору і вибраного в ньому образу. userId береться з токена. */
export type RecordTryRequest = {
  generationId: string;
  scorerVersion: string;
  chosenOutfitKey: string;
  outfits: TryShownOutfit[];
};

export type RecordTryResponse = {
  eventId: string;
  duplicate: boolean;
};

// --- Поп-ап оцінки ---

export type PromptItem = TryShownItem;

export type PromptResponse = {
  promptId: string;
  outfit: { items: PromptItem[] };
  tryAt: string;
};

export type PromptShownResponse = {
  promptId: string;
  status: string;
  askedCount: number;
  nextAllowedAt: string | null;
};

export type AnswerPromptRequest = {
  rating: number; // 1..5
  tags: string[]; // лише при оцінці 1..3
};

export type FeedbackTag = {
  code: string;
  category: string;
  sortOrder: number;
};

// Оцінка, до якої (включно) можна вказувати теги; дзеркало AnswerPromptEndpoint.MaxRatingWithTags
export const MAX_RATING_WITH_TAGS = 3;

export const personalizationApi = {
  recordTry: (request: RecordTryRequest) =>
    httpClient.post<RecordTryResponse>("/personalization/try", request, {
      headers: { "Content-Type": "application/json" },
    }),

  /** 200 з prompt'ом або 204 (порожнє тіло): показувати нічого. Стан на сервері не змінює. */
  getPrompt: async (): Promise<PromptResponse | null> => {
    const res = await httpClient.get<PromptResponse | "">("/personalization/prompt");
    return res.status === 200 && res.data ? res.data : null;
  },

  // Порожній JSON-об'єкт потрібен, бо без тіла й Content-Type сервіс відповідає 415 і показ не фіксується
  markShown: (promptId: string) =>
    httpClient.post<PromptShownResponse>(`/personalization/prompt/${promptId}/shown`, {}, {
      headers: { "Content-Type": "application/json" },
    }),

  dismiss: (promptId: string) =>
    httpClient.post(`/personalization/prompt/${promptId}/dismiss`, {}, {
      headers: { "Content-Type": "application/json" },
    }),

  answer: (promptId: string, request: AnswerPromptRequest) =>
    httpClient.post(`/personalization/prompt/${promptId}/answer`, request, {
      headers: { "Content-Type": "application/json" },
    }),

  getTags: () => httpClient.get<{ tags: FeedbackTag[] }>("/personalization/tags"),
};
