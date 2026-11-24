import { useQuery } from "@tanstack/react-query";
import { suggestionsApi } from "@/api/offers/suggestionsApi";

/** Поради Gap Analysis для гардероба користувача. Запит іде лише коли крок «Чого бракує» відкритий. */
export const useSuggestions = (userId: string | null, topN: number, enabled: boolean) =>
  useQuery({
    queryKey: ["offers", "suggestions", userId, topN],
    queryFn: async () => (await suggestionsApi.getSuggestions(userId!, topN)).data,
    enabled: enabled && !!userId,
    staleTime: 60 * 1000,
  });
