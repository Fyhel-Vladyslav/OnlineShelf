import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { isAxiosError } from "axios";
import { personalizationApi } from "@/api/personalization/personalizationApi";
import type { AnswerPromptRequest, PromptResponse } from "@/api/personalization/personalizationApi";
import { authService } from "@/hooks/jwtauth/AuthService";

const promptKey = (userId: string | null) => ["personalization", "prompt", userId] as const;

/**
 * Чи є поп-ап оцінки образу. GET нічого не змінює на сервері, тому один запит на сесію: без refetch при фокусі
 * й ремаунті (інакше prompt, який користувач ще не закрив, міг би «блимати»).
 */
export const useFeedbackPrompt = (enabled: boolean) => {
  const userId = authService.getUserId();

  return useQuery<PromptResponse | null>({
    queryKey: promptKey(userId),
    queryFn: personalizationApi.getPrompt,
    enabled: enabled && !!userId,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  });
};

/** Коди активних тегів (відображення тексту: feedbackTags.ts). */
export const useFeedbackTags = (enabled: boolean) =>
  useQuery({
    queryKey: ["personalization", "tags"],
    queryFn: async () => (await personalizationApi.getTags()).data.tags,
    enabled,
    staleTime: 1000 * 60 * 60,
  });

/** Дії над prompt'ом: показ, закриття без відповіді, відповідь. */
export const useFeedbackPromptActions = () => {
  const queryClient = useQueryClient();
  const userId = authService.getUserId();

  // Prompt опрацьований: прибираємо з кешу, щоб він не з'явився знову до наступного запуску застосунку
  const clear = () => queryClient.setQueryData(promptKey(userId), null);

  const markShown = useMutation({
    mutationFn: (promptId: string) => personalizationApi.markShown(promptId),
  });

  const dismiss = useMutation({
    mutationFn: (promptId: string) => personalizationApi.dismiss(promptId),
    onSettled: clear,
  });

  const answer = useMutation({
    mutationFn: ({ promptId, ...request }: AnswerPromptRequest & { promptId: string }) =>
      personalizationApi.answer(promptId, request),
    onSuccess: clear,
    // 409: на цей prompt уже відповіли (наприклад, в іншій вкладці), тож він теж опрацьований
    onError: (error) => {
      if (isAxiosError(error) && error.response?.status === 409) clear();
    },
  });

  return { markShown, dismiss, answer };
};
