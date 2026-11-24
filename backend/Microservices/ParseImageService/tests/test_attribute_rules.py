"""Правила сезону і візерунка без моделей. Запуск з папки ParseImageService: python -m pytest tests/test_attribute_rules.py"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from app.core.season_rules import season_values_for_type
from app.models.pattern_detector.pattern_detector import SOLID, apply_solid_prior, pick_pattern


def test_summer_and_winter_types_get_a_season_value():
    assert season_values_for_type("Shorts")[0] == "midle summer"
    assert season_values_for_type("coat")[0] == "midle winter"


def test_other_types_are_all_season():
    assert season_values_for_type("pants") == ()
    assert season_values_for_type("top, t-shirt, sweatshirt") == ()
    assert season_values_for_type("") == ()


def test_pattern_needs_confident_match_otherwise_solid():
    assert pick_pattern({SOLID: 0.4, "stripes": 0.6}) == "stripes"
    assert pick_pattern({SOLID: 0.6, "stripes": 0.4}) == SOLID
    assert pick_pattern({SOLID: 0.3, "stripes": 0.35, "dots": 0.35}) == SOLID


def test_solid_prior_turns_borderline_pattern_into_solid():
    probabilities = {SOLID: 0.27, "distressed": 0.65, "logo print": 0.08}
    assert pick_pattern(probabilities) == "distressed"
    assert pick_pattern(apply_solid_prior(probabilities)) == SOLID
    assert abs(sum(apply_solid_prior(probabilities).values()) - 1) < 1e-9
