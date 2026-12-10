import { useMemo } from "react";
import { useAttributeValues } from "./useAttributeValues";

/** Довідник типів речей (атрибут «Type») і підпис за ключем: спільне місце для всіх, хто показує тип речі. */
export const useTypeOptions = () => {
  const { data: attributes } = useAttributeValues();

  return useMemo(() => {
    const typeOptions = attributes?.find((a) => a.typeName === "Type")?.options ?? [];
    const typeLabel = (key: number) => typeOptions.find((o) => o.key === key)?.value ?? `тип ${key}`;
    return { typeOptions, typeLabel };
  }, [attributes]);
};
