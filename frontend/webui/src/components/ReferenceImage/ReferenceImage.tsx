import React from 'react';
import { useImage } from '@/hooks/items/useImage';

interface ReferenceImageProps extends Omit<React.ImgHTMLAttributes<HTMLImageElement>, 'src'> {
  /** Імʼя файла в ImageService (bigImage). */
  name: string;
}

/**
 * Фото еталонного образу. Ендпоінт get-image вимагає JWT, а тег <img> заголовок Authorization не надсилає,
 * тому фото вантажиться через httpClient (useImage, з кешем react-query) і показується як blob-URL.
 */
export const ReferenceImage: React.FC<ReferenceImageProps> = ({ name, alt, ...rest }) => {
  const { data: src } = useImage(name);

  // Поки фото вантажиться, <img> без src: розмір задає контейнер, як і раніше
  return <img src={src} alt={alt} {...rest} />;
};
