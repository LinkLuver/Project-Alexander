###############################################################################
# AGES - every entry an age can have
###############################################################################
#
# Checked on game 1.4.10 (2026-12-23) against the vanilla age file, the in-game
# texts and the game program. The game reads exactly the 19 entries below. Any
# other name logs "Unexpected token". Vanilla uses 18 of them (not min_price).
#
# An age is one block:
#
#   age_1_princes = {
#       year = 431
#       price_stability = 0.1
#       bureaucracy_maintenance_multiplier = 1.0
#       modifier = {
#           expected_army_size_modifier = 1.0
#       }
#   }
#
# "Default" is what you get when an entry is left out. A default is not always
# harmless: see bureaucracy_maintenance_multiplier.
# Decimals are fractions: 0.25 = 25%.
# "Vanilla" lists the six vanilla ages in order: Traditions, Renaissance,
# Discovery, Reformation, Absolutism, Revolutions ("-" = left out).


###############################################################################
# WHEN THE AGE RUNS
###############################################################################

# year = <whole number>                                              default 1
#     The year the age starts. It ends when the next age's year arrives. The
#     game sorts ages by this value, so their order in the file does not matter.
#     PA's calendar is AUC: 450 = 304 BCE.
#     Vanilla: 1, 1342, 1437, 1537, 1637, 1737


###############################################################################
# MODIFIER BLOCKS
###############################################################################
# All three hold country modifiers, apply to every country while the age is
# current, and are read the same way by the game.

# modifier = { <modifier> = <value> }                            default empty
#     In-game heading: "For all countries when active:"
#     Vanilla uses it for settings that change from age to age. Each age states
#     the full value, not the difference from the age before: nothing adds up
#     across ages.
#     The game lists the war, trade, exploration, mercenary and hegemon entries
#     further down under this same heading.
#
# unique = { <modifier> = <value> }                              default empty
#     In-game heading: "Only in this age, countries get:"
#     Vanilla uses it for each age's one-off bonus. The separate heading is the
#     only difference from "modifier" that could be confirmed.
#
# goods_demand = { global_<good>_pop_demand = <value> }          default empty
#     In-game heading: "Goods demand changes in this age:"
#     Changes how much pops want a good: -0.75 = 75% less, 1.0 = twice as much.
#     One modifier per good.
#     grapes, long_weaponry, ranged_weaponry, short_weaponry and siege_equipment
#     have no entry in main_menu/common/modifier_type_definitions yet: check the
#     error log if you use one of them.

# Modifiers vanilla puts in "modifier":
#   expected_army_size_modifier           army the estates expect (1.0 = double)
#   expected_navy_size_modifier           navy the estates expect (-0.5 = half)
#   levy_maintenance_modifier             what levies cost to maintain
#   global_navy_levy_size_modifier        size of navy levies
#   lack_of_control_impact_on_warscore    how much low control affects war score
#   global_war_score_efficiency           war score cost of taking territory
#   antagonism_religion_influence         weight of religion in antagonism
#   antagonism_culture_influence          weight of culture in antagonism
#   antagonism_government_type_influence  weight of government type
#   antagonism_societal_value_influence   weight of societal value differences
#   global_free_building_levels_modifier  supported building levels
#   estate_building_destruction_satisfaction_impact
#                                         satisfaction hit for destroying an
#                                         estate's building
#   construction_center_max_level         highest construction center level
#   subject_loyalty                       loyalty of subjects
#   subject_pays_colonial_cost_modifier   income from colonial subjects
#
# Modifiers vanilla puts in "unique":
#   Renaissance:  diplomatic_capacity_modifier, cultural_tradition_modifier
#   Discovery:    exploration_mission_speed, colonial_maintenance_efficiency
#   Reformation:  global_pop_conversion_speed_modifier,
#                 merchant_maintenance_efficiency
#   Absolutism:   revoke_privilege_cost_modifier,
#                 global_integration_speed_modifier
#   Revolutions:  global_war_score_efficiency, subject_loyalty


###############################################################################
# PRICES AND TRADE
###############################################################################

# price_stability = <decimal>                                      default 1.0
#     How far prices can move from a good's base price. The target price runs
#     from (base x price_stability) when supply swamps demand up to
#     (base / price_stability) when demand swamps supply.
#     1.0 = prices do not move. Smaller = bigger swings.
#     Vanilla: 0.1, 0.1, 0.08, 0.06, 0.04, 0.02

# min_price = <decimal>                                            default 0.1
#     Lowest price, as a multiple of the base price (0.1 = 10%).
#     Vanilla never sets it.

# max_price = <decimal>                                            default 5.0
#     Highest price, as a multiple of the base price (3 = 300%).
#     Vanilla: 3, 3, 4, 5, 5, 5
#
#     The game logs an error if max_price is not above min_price, if either is
#     below 0, or if either is exactly 1.

# known_goods_demand_threshold = <number>                           default 50
#     When pops start wanting a good their market does not already have: their
#     country's known_in_country:<good> value must be above this number.
#     Lower = foreign goods catch on sooner.
#     The trigger pop_knows_about_goods asks the same question.
#     Vanilla: 100, 80, 60, 40, 20, 10

# burgher_max_trade_range = <number>                               default 600
#     The furthest burghers will trade. This is from the game's label for it:
#     the unit and the exact rule were not traced.
#     Vanilla: 600, 700, 800, 900, 1000, 1100


###############################################################################
# ECONOMY AND GOVERNMENT
###############################################################################

# efficiency = <decimal>                                           default 1.0
#     Multiplier on the production efficiency a building gets from its levels.
#     1.0 = the full bonus, 0.5 = half of it.
#     Vanilla: 1.0, 0.8, 0.6, 0.4, 0.2, 0.1

# bureaucracy_maintenance_multiplier = <decimal>                 default 0 (!)
#     Multiplies what bureaucracies cost to maintain. 1.0 = normal cost.
#     ALWAYS SET IT. Left out it is 0, which makes bureaucracies free.
#     Vanilla: 0.6, 0.7, 0.8, 0.9, 1.0, 1.1

# hegemons_allowed = yes / no                                       default no
#     Whether hegemons can be proclaimed during this age.
#     Vanilla: -, -, yes, yes, yes, yes

# victory_card = <whole number>                                      default 0
#     How many victory cards a country can hold in this age. A victory card is
#     a goal to own, control and core a whole area, which gives score.
#     Vanilla: 0, 1, 2, 3, 4, 5

# months_for_exploration_spread = <whole number>                     default 0
#     Months before a discovery spreads to other countries. The age in which the
#     exploration finishes decides the value. 1800 = 150 years.
#     Vanilla: 1800, 1800, 1800, 1200, 600, 300


###############################################################################
# WAR
###############################################################################

# war_score_from_battles = <decimal>                                 default 0
#     Changes the war score battles give: -0.1 = 10% less.
#     Vanilla: -, -, -0.05, -0.1, -0.15, -0.2

# mercenaries = <decimal>                                            default 0
#     Changes the number of mercenaries: 0.25 = 25% more, -0.9 = 90% fewer.
#     Vanilla: -, 0.25, -, -, -0.4, -0.9

# mercenary_starting_experience = <number>                           default 0
#     Experience newly raised mercenaries start with.
#     Vanilla: 25, 30, 25, 20, 10, 5


###############################################################################
# AI
###############################################################################

# max_ai_privilege_per_estate = { <estate> = <number> }          default empty
# min_ai_privilege_per_estate = { <estate> = <number> }          default empty
#     Only for the AI: the most and the fewest privileges it aims to keep for
#     each estate. Vanilla's note on these: "AI will regularly evaluate swapping
#     privilege if not filled (expensive)".
#     This meaning is read from the names and that note, not from the AI code.
#     Estates vanilla lists: nobles_estate, clergy_estate, burghers_estate,
#     peasants_estate, dhimmi_estate, tribes_estate, cossacks_estate
#     Vanilla max for nobles: 8, 8, 8, 7, 4, 0
#     Vanilla min for nobles: 5, 5, 5, 4, 3, 0


###############################################################################
# OUTSIDE THIS FOLDER
###############################################################################
# Name and description:  <age key> and <age key>_desc
#                        in main_menu/localization/english
# Icon:                  main_menu/gfx/interface/icons/age/<age key>.dds
#                        (without one the default icon shows)
# Advances, institutions and government reforms attach to an age with
#     age = <age key>
