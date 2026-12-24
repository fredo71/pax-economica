using System.Text.Json.Serialization;

// what the page shows of a game, as flat lists: no formulas, nothing left to look up. a Path is what the page sends back
// to ask for the actions of a province or an entity.
// game.ts declares the same fields by hand, so renaming one here means renaming it there
public record GameView(List<ProvinceView> Provinces, List<EntityView> Entities);

public record ProvinceView(string Id, string Path, string Name, OwnerView Owner, List<InstitutionView> Institutions);

// Id is unique in the whole game ("bel.army_1"). Location is a province's id, or null when it stands nowhere
public record EntityView(string Id, string Path, string Name, OwnerView Owner, string? Location);

public record OwnerView(string Name, string Colour);

public record InstitutionView(string Name, string DisplayName, List<ValueView> Values);

public record ValueView(string DisplayName, [property: JsonConverter(typeof(ResultJsonConverter))] Result Figure, string Unit, string Description);

public static class GameViewBuilder
{
    static readonly OwnerView Nobody = new("Nobody", "#9a9a9a");            // the owner of every province that belongs to no nation

    public static GameView Build(GameState state)
    {
        List<ProvinceView> provinces = BuildProvinces(state);
        List<EntityView> entities = BuildEntities(state);
        return new GameView(provinces, entities);
    }

    static List<ProvinceView> BuildProvinces(GameState state)
    {
        List<ProvinceView> provinces = [];
        foreach ((string id, Province province) in state.Provinces)
        {
            string ownerTag = ((ActorResult)province.Owner.CalculatedValue).ActorTag;
            OwnerView owner = BuildOwner(state, ownerTag);
            List<InstitutionView> institutions = BuildInstitutions(province.Institutions);
            string path = $"{GameState.ProvincesPathRoot}.{id}";
            provinces.Add(new ProvinceView(id, path, province.Name, owner, institutions));
        }
        return provinces;
    }

    static List<EntityView> BuildEntities(GameState state)
    {
        List<EntityView> entities = [];
        foreach ((string ownerTag, Actor actor) in state.Actors)
        {
            OwnerView owner = BuildOwner(state, ownerTag);
            foreach ((string idWithinOwner, Entity entity) in actor.Entities)
            {
                string id = $"{ownerTag}.{idWithinOwner}";
                string path = $"{GameState.ActorsPathRoot}.{ownerTag}.{Actor.EntitiesStep}.{idWithinOwner}";
                string provinceId = ((ProvinceResult)entity.Location.CalculatedValue).ProvinceId;
                string? location = provinceId == GameState.NowhereId ? null : provinceId;
                entities.Add(new EntityView(id, path, entity.Name, owner, location));
            }
        }
        return entities;
    }

    static OwnerView BuildOwner(GameState state, string ownerTag)
    {
        if (ownerTag == GameState.NobodyTag) return Nobody;
        Actor actor = state.Actors[ownerTag];
        return new OwnerView(actor.Name, actor.Colour);
    }

    static List<InstitutionView> BuildInstitutions(Dictionary<string, Institution> institutions)
    {
        List<InstitutionView> institutionViews = [];
        foreach ((string name, Institution institution) in institutions)
        {
            List<ValueView> values = [];
            foreach (Value value in institution.Values.Values)
            {
                values.Add(new ValueView(value.DisplayName, value.CalculatedValue, value.Unit, value.Description));
            }
            institutionViews.Add(new InstitutionView(name, institution.DisplayName, values));
        }
        return institutionViews;
    }
}
