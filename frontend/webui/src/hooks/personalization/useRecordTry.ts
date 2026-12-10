import { useMutation } from "@tanstack/react-query";
import { personalizationApi } from "@/api/personalization/personalizationApi";
import type { RecordTryRequest, RecordTryResponse } from "@/api/personalization/personalizationApi";
import { useNotification } from "@/notification/useNotification";
import { notificationColours } from "@/notification/notificationColours";

/** «Спробую»: повторний клік по тому самому образу сервер приймає як duplicate, тож це не помилка. */
export const useRecordTry = () => {
  const { notify } = useNotification();

  return useMutation<RecordTryResponse, Error, RecordTryRequest>({
    mutationFn: async (request) => {
      const res = await personalizationApi.recordTry(request);
      return res.data;
    },
    onError: () => {
      notify({ text: "Не вдалося зберегти вибір образу. Спробуйте ще раз.", colour: notificationColours.Red, time: 6000 });
    },
  });
};
