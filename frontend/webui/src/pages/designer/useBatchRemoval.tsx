import { Modal } from "antd";
import type { ReferenceBatchSummary } from "@/api/offers/referenceApi";
import { useDeleteReferenceBatch } from "@/hooks/offers/useReference";

const photoCount = (b: ReferenceBatchSummary) =>
  b.photos.queued + b.photos.processing + b.photos.done + b.photos.noItems + b.photos.failed;

/**
 * Видалення партії з підтвердженням. Партію з прийнятими образами видалити не можна:
 * замість підтвердження показуємо попередження, що її образи спершу треба відхилити або повернути на перегляд.
 *
 * `modalHolder` потрібно змонтувати всередині LightSurface: статичний Modal.confirm брав би тему застосунку,
 * а так вікно отримує темний текст на світлому тлі.
 */
export const useBatchRemoval = () => {
  const deleteBatch = useDeleteReferenceBatch();
  const [modal, modalHolder] = Modal.useModal();

  const requestDelete = (batch: ReferenceBatchSummary) => {
    if (batch.outfits.approved > 0) {
      modal.warning({
        title: "Партію не можна видалити",
        content: `У партії «${batch.name}» є прийняті образи: ${batch.outfits.approved}. Партії з прийнятими фото видаляти не можна. `
          + "Спершу відправте їх на перегляд або відхиліть на вкладці «Огляд» (фільтр «Прийнято»).",
        okText: "Зрозуміло",
        centered: true,
      });
      return;
    }

    modal.confirm({
      title: `Видалити партію «${batch.name}»?`,
      content: `Буде видалено фото (${photoCount(batch)}) і результати їх розбору. Дію не можна скасувати.`,
      okText: "Видалити",
      okButtonProps: { danger: true },
      cancelText: "Скасувати",
      centered: true,
      onOk: () => deleteBatch.mutateAsync(batch.id).catch(() => undefined),
    });
  };

  const deletingId = deleteBatch.isPending ? deleteBatch.variables : undefined;

  return { requestDelete, modalHolder, deletingId };
};
