import { useMutation } from "@tanstack/react-query";
import { itemsApi } from "@/api/shelfs/itemsApi.ts";
import { RecognizedImageAttributes } from "@/hooks/image/useRecogniozeExistingImage";

// Розпізнавання ще не збереженого фото: файл іде на сервер напряму, без запису в сховище зображень
export const useRecognizeImageFile = () => {
  return useMutation<RecognizedImageAttributes | null, unknown, File>({
    mutationFn: async (image: File) => {
      const response = await itemsApi.recognizeImageFile(image);
      return RecognizedImageAttributes.fromResponseData(response.data);
    },
  });
};
