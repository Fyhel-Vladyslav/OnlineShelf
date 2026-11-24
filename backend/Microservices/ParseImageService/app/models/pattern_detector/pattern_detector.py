import cv2
import numpy as np
import torch
from PIL import Image

# Назви значень збігаються з довідником Pattern у ShelfsService (get_key_by_value порівнює без урахування регістру).
SOLID = "solid (no pattern)"

PATTERN_PROMPTS = {
    SOLID: ["a photo of a plain solid-colored garment with no pattern", "a photo of a single-color fabric"],
    "stripes": ["a photo of a striped garment", "a photo of fabric with stripes"],
    "floral": ["a photo of a floral print garment", "a photo of fabric with flowers"],
    "camouflage": ["a photo of a camouflage garment", "a photo of camo print fabric"],
    "dots": ["a photo of a polka dot garment", "a photo of fabric with dots"],
    "logo print": ["a photo of a garment with a large logo or graphic print", "a photo of a t-shirt with a printed design"],
    "glitter": ["a photo of a sparkly sequin garment", "a photo of glitter fabric"],
    "distressed": ["a photo of ripped distressed jeans", "a photo of a garment with tears and frayed holes"],
}

# Більшість речей однотонні, тому візерунок обираємо лише при впевненому збігу. Поріг підібрано на синтетичних
# зразках і фото в ParseImageService/tests, на реальних даних не калібрований.
MIN_PATTERN_PROBABILITY = 0.5

# Апріорна перевага однотонного: більшість речей без візерунка, а опис «distressed» хибно спрацьовує на джинсі й кишенях.
# Множник на ймовірність однотонного до порівняння з порогом.
SOLID_PRIOR = 4.0


def apply_solid_prior(probabilities: dict[str, float], prior: float = SOLID_PRIOR) -> dict[str, float]:
    weighted = {name: p * (prior if name == SOLID else 1.0) for name, p in probabilities.items()}
    total = sum(weighted.values())
    return {name: p / total for name, p in weighted.items()}


def pick_pattern(probabilities: dict[str, float], threshold: float = MIN_PATTERN_PROBABILITY) -> str:
    """Найімовірніший візерунок, якщо його ймовірність не менша за поріг, інакше однотонна річ."""
    best = max(probabilities, key=probabilities.get)
    return best if best != SOLID and probabilities[best] >= threshold else SOLID


class PatternDetector:
    """Zero-shot визначення візерунка FashionCLIP: модель і процесор спільні з MaterialDetector."""

    def __init__(self, model, processor):
        self.model = model
        self.processor = processor
        self.names = list(PATTERN_PROMPTS)
        # Кілька описів на візерунок: рядок на візерунок = середній нормований вектор його описів
        texts = [text for prompts in PATTERN_PROMPTS.values() for text in prompts]
        features = self._embed_texts(texts)
        ends = np.cumsum([len(prompts) for prompts in PATTERN_PROMPTS.values()])
        means = np.stack([part.mean(axis=0) for part in np.split(features, ends[:-1])])
        self.text_features = means / np.linalg.norm(means, axis=1, keepdims=True)

    def _embed_texts(self, texts: list[str]) -> np.ndarray:
        inputs = self.processor(text=texts, return_tensors="pt", padding=True).to(self.model.device)
        with torch.no_grad():
            features = self.model.get_text_features(**inputs)
        # transformers 5.x повертає BaseModelOutputWithPooling, 4.x — тензор
        if not isinstance(features, torch.Tensor):
            features = features.pooler_output
        features = features / features.norm(dim=-1, keepdim=True)
        return features.cpu().numpy()

    def probabilities(self, crop_bgr: np.ndarray) -> dict[str, float]:
        image = Image.fromarray(cv2.cvtColor(crop_bgr, cv2.COLOR_BGR2RGB))
        inputs = self.processor(images=image, return_tensors="pt").to(self.model.device)
        with torch.no_grad():
            features = self.model.get_image_features(**inputs)
        if not isinstance(features, torch.Tensor):
            features = features.pooler_output
        features = (features / features.norm(dim=-1, keepdim=True)).cpu().numpy()[0]

        # 100 — температура CLIP (logit_scale), як у MaterialDetector
        logits = 100.0 * (self.text_features @ features)
        exp = np.exp(logits - logits.max())
        return dict(zip(self.names, (exp / exp.sum()).tolist()))

    def predict_pattern(self, crop_bgr: np.ndarray) -> str:
        if crop_bgr is None or crop_bgr.size == 0:
            return SOLID
        try:
            return pick_pattern(apply_solid_prior(self.probabilities(crop_bgr)))
        except Exception as e:
            print(f"❌ Помилка PatternDetector: {e}")
            return SOLID
