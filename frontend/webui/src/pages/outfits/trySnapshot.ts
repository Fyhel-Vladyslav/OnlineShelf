import type { GenerateOutfitsResponse } from '@/api/offers/offersApi';
import type { RecordTryRequest } from '@/api/personalization/personalizationApi';

/**
 * Знімок «Спробую»: увесь показаний набір (у порядку показу) і вибраний у ньому образ.
 * Бекенд перевіряє, що chosenOutfitKey є серед образів, а в кожному образі щонайменше дві речі.
 */
export const buildTrySnapshot = (result: GenerateOutfitsResponse, chosenOutfitKey: string): RecordTryRequest => ({
  generationId: result.generationId,
  scorerVersion: result.scorerVersion,
  chosenOutfitKey,
  outfits: result.outfits.map((outfit, index) => ({
    outfitKey: outfit.outfitKey,
    position: index + 1,
    finalScore: outfit.finalScore,
    personalMultiplier: outfit.personalMultiplier,
    modelScore: outfit.modelScore,
    items: outfit.items.map((item) => ({
      itemId: item.itemId,
      name: item.name,
      slot: item.slot,
      colorMain: item.colorMain,
      colorSecond: item.colorSecond,
      pattern: item.pattern,
      isVirtual: item.isVirtual,
    })),
  })),
});
