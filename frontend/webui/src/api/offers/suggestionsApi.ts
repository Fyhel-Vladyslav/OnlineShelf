import { httpClient } from "../httpClient";

export type SuggestionBox = { x1: number; y1: number; x2: number; y2: number };

export type SuggestionMatchedItem = {
  itemId: string;
  name: string;
  bigImage: string | null;
  slot: string;
  similarity: number;
};

export type SuggestionMissingItem = {
  slot: string;
  attributeType: number;
  colorMain: string;
  colorSecond: string;
  box: SuggestionBox;
};

export type SuggestionItem = {
  outfitId: string;
  photoId: string;
  bigImage: string;
  imageWidth: number | null;
  imageHeight: number | null;
  modelScore: number;
  matched: SuggestionMatchedItem[];
  missing: SuggestionMissingItem[];
};

export type GetSuggestionsResponse = {
  suggestions: SuggestionItem[];
  warnings: string[];
};

export const suggestionsApi = {
  getSuggestions: (userId: string, topN: number) =>
    httpClient.get<GetSuggestionsResponse>("/offers/suggestions", { params: { userId, topN } }),
};
