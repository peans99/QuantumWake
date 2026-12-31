namespace Quantumwake.WebTests;

/// <summary>
/// The live map (1.4.67): "we need to fill our feature gap on look and feel"
/// (Nicolas, 2026-12-29). While the Map is up it reads the telemetry the MFD's
/// QUANTUM page reads, puts the ship on the jump line at the share of the
/// distance covered, and shows a card with the clock - or, between jumps, the
/// place you are at and what it offers.
/// </summary>
public class MapLiveTests
{
    private static Page Loaded()
    {
        var page = new Page();
        page.Do("""
            atlas = [
              { rawId: 'levski', name: 'Levski', system: 'Nyx', body: 'Delamar', kind: 'City', visits: 3 },
              { rawId: 'nyx1', name: 'Nyx I', system: 'Nyx', body: 'Nyx I', kind: 'Planet', visits: 1 }
            ];
            nodeAt.set('levski', { x: 0, y: 0 });
            nodeAt.set('nyx1', { x: 100, y: 0 });
            hereId = 'levski';
            var jumpTo = (state, extra = {}, leg = {}) => {
              telemetryReading = { available: true, enabled: true, link: 'streaming', ageMs: 100, lit: {}, figures: {},
                quantumLeg: { from: 'Levski', system: 'Nyx', to: 'Nyx I',
                  startedAt: new Date(Date.now() - 60000).toISOString(), travelledAt: new Date(Date.now() - 50000).toISOString(),
                  startMetres: 40e9, startEta: 120, ...leg },
                values: { 'vehicle.state.class_name': 'RSI_Zeus_CL', 'vehicle.state.quantum_travel.state': state,
                  'vehicle.state.quantum_travel.destination.display_name': 'Nyx I', ...extra } };
              telemetryReadAt = Date.now();
            };
            """);
        return page;
    }

    [Fact]
    public void A_jump_puts_the_ship_on_the_line_at_the_distance_covered_and_shows_the_clock()
    {
        var page = Loaded();
        page.Do("""
            jumpTo('TRAVELING', { 'vehicle.state.quantum_travel.eta_seconds': 75, 'vehicle.state.quantum_travel.remaining_distance_m': 10e9 });
            renderMapLive();
            """);

        var card = page.NodeText("#map-live");
        Assert.Contains("In quantum to", card);
        Assert.Contains("Nyx I", card);
        Assert.Contains("1:15", card);
        Assert.Contains("10.00 Gm left", card);
        Assert.Contains("From Levski", card);
        Assert.False(page.Truth("$('#map-live').hidden"));
        Assert.Equal("levski|nyx1", page.Text("drawnTravelKey"));
        // A quarter of 40 Gm is left, so the ship is three quarters along a 100-unit line.
        Assert.Equal("translate(75.00 0.00)", page.Text("travelGeometry.ship.getAttribute('transform')"));
        Assert.Equal("75%", page.Text("mapLiveParts.fill.style.width"));
    }

    private static Page Told()
    {
        var page = Loaded();
        page.Do("""
            atlas = [
              { rawId: 'tress', name: 'Port Tressler', system: 'Stanton', body: 'microTech', kind: 'Station' },
              { rawId: 'lor', name: 'Lorville', system: 'Stanton', body: 'Hurston', kind: 'City' },
              { rawId: 'd1', name: 'Derelict Outpost', system: 'Pyro', body: 'Monox', kind: 'Outpost' },
              { rawId: 'd2', name: 'Derelict Outpost', system: 'Pyro', body: 'Bloom', kind: 'Outpost' }
            ];
            var at = (place, log = null) => herePlaceId({ connected: true, inGame: true, gameState: 'playing', locationId: log, where: place.length ? { source: 'game', place: place[place.length - 1], chain: place, within: [] } : null });
            var tressler = ['Stanton System', 'Stanton', 'microTech', 'Port Tressler'];
            """);
        return page;
    }

    [Fact]
    public void The_stream_puts_you_on_the_map_when_the_log_has_not()
    {
        var page = Told();

        Assert.Equal("tress", page.Text("at(tressler)"));
        // A room inside it is still Port Tressler, and the stream beats an older log line.
        Assert.Equal("tress", page.Text("at([...tressler, 'Habs'], 'lor')"));
        page.Do("setHere(at(tressler)); renderMapLive();");
        Assert.Contains("Port Tressler", page.NodeText("#map-live"));
    }

    [Fact]
    public void Undocking_keeps_the_last_place_until_something_newer_is_named()
    {
        var page = Told();
        page.Do("at(tressler);");

        Assert.Equal("tress", page.Text("at(['Stanton System'])"));
        Assert.Equal("lor", page.Text("at(['Stanton System'], 'lor')"));
        Assert.Equal("lor", page.Text("at([], 'lor')"));
    }

    [Fact]
    public void A_name_many_places_share_is_only_used_when_its_body_settles_it()
    {
        var page = Told();

        Assert.True(page.Truth("at(['Pyro System', 'Pyro', 'Derelict Outpost']) === null"));
        Assert.Equal("d2", page.Text("at(['Pyro System', 'Pyro', 'Bloom', 'Derelict Outpost'])"));
        Assert.True(page.Truth("toldPlace({ where: { source: 'game', chain: ['Nyx System', 'Nyx', 'Port Tressler'] } }) === null"));
    }

    [Fact]
    public void A_poll_between_jumps_does_not_redraw_the_travel_marker()
    {
        var page = Loaded();
        page.Do("""
            renderMapLive();
            var travelUpdates = 0;
            placeTravelShip = () => travelUpdates++;
            renderMapLive();
            renderMapLive();
            """);

        Assert.Equal(0, page.Number("travelUpdates"));
    }

    [Fact]
    public void The_ship_moves_without_the_line_being_redrawn()
    {
        var page = Loaded();
        page.Do("""
            jumpTo('TRAVELING', { 'vehicle.state.quantum_travel.eta_seconds': 75, 'vehicle.state.quantum_travel.remaining_distance_m': 10e9 });
            renderMapLive();
            var firstShip = travelGeometry.ship;
            jumpTo('TRAVELING', { 'vehicle.state.quantum_travel.eta_seconds': 30, 'vehicle.state.quantum_travel.remaining_distance_m': 4e9 });
            renderMapLive();
            """);

        // The same element moved: rebuilding it would restart the marching dashes.
        Assert.True(page.Truth("travelGeometry.ship === firstShip"));
        Assert.Equal("translate(90.00 0.00)", page.Text("travelGeometry.ship.getAttribute('transform')"));
        Assert.Contains("0:30", page.NodeText("#map-live"));
    }

    [Fact]
    public void Lining_up_holds_the_ship_at_the_start_and_shows_the_calibration()
    {
        var page = Loaded();
        page.Do("""
            jumpTo('ALIGNING', { 'vehicle.state.quantum_travel.spool_ratio': 1, 'vehicle.state.quantum_travel.calibration_ratio': 0.4 },
              { travelledAt: null, startMetres: null, startEta: null });
            renderMapLive();
            """);

        var card = page.NodeText("#map-live");
        Assert.Contains("Aligning for", card);
        Assert.Contains("CAL 40%", card);
        Assert.Equal("translate(0.00 0.00)", page.Text("travelGeometry.ship.getAttribute('transform')"));
    }

    [Fact]
    public void A_destination_the_map_does_not_know_is_said_rather_than_drawn_to_nowhere()
    {
        var page = Loaded();
        page.Do("""
            jumpTo('TRAVELING', { 'vehicle.state.quantum_travel.destination.display_name': 'Somewhere Uncharted',
              'vehicle.state.quantum_travel.eta_seconds': 40, 'vehicle.state.quantum_travel.remaining_distance_m': 9e9 },
              { to: 'Somewhere Uncharted' });
            travelId = null;
            renderMapLive();
            """);

        Assert.Contains("Not on this map", page.NodeText("#map-live"));
        Assert.True(page.Truth("travelGeometry === null"));
    }

    [Fact]
    public void A_destination_that_arrives_with_the_atlas_loses_its_note()
    {
        var page = Loaded();
        page.Do("""
            var known = atlas; atlas = [];
            jumpTo('TRAVELING', { 'vehicle.state.quantum_travel.eta_seconds': 75, 'vehicle.state.quantum_travel.remaining_distance_m': 10e9 });
            renderMapLive();
            """);
        Assert.Contains("Not on this map", page.NodeText("#map-live"));

        // The atlas lands after the card; the next reading takes the note away.
        page.Do("atlas = known; $('#map-mode').value = 'system'; $('#map-system').value = 'Nyx'; renderMapLive();");
        Assert.DoesNotContain("Not on this map", page.NodeText("#map-live"));
    }

    [Fact]
    public void A_destination_in_another_system_offers_to_show_that_system()
    {
        var page = Loaded();
        page.Do("""
            atlas.push({ rawId: 'mt', name: 'microTech', system: 'Stanton', body: 'microTech', kind: 'Planet', visits: 4 });
            $('#map-mode').value = 'system'; $('#map-system').value = 'Nyx';
            jumpTo('TRAVELING', { 'vehicle.state.quantum_travel.destination.display_name': 'microTech',
              'vehicle.state.quantum_travel.eta_seconds': 98, 'vehicle.state.quantum_travel.remaining_distance_m': 15.24e9 },
              { from: null, system: 'Stanton', to: 'microTech' });
            renderMapLive();
            """);

        var card = page.NodeText("#map-live");
        Assert.Contains("From open space · Stanton", card);
        Assert.Contains("In Stanton.", card);
        Assert.Contains("Show Stanton", card);
    }

    [Fact]
    public void Between_jumps_the_card_is_the_place_you_are_at_and_says_where_that_comes_from()
    {
        var page = Loaded();
        page.Do("renderMapLive();");

        var card = page.NodeText("#map-live");
        Assert.Contains("You are at", card);
        Assert.Contains("Levski", card);
        Assert.Contains("Delamar · Nyx", card);
        Assert.Contains("last place the game named", card);
    }

    [Fact]
    public void A_stale_stream_shows_no_jump()
    {
        var page = Loaded();
        page.Do("""
            jumpTo('TRAVELING', { 'vehicle.state.quantum_travel.eta_seconds': 75, 'vehicle.state.quantum_travel.remaining_distance_m': 10e9 });
            telemetryReadAt = Date.now() - 5000;
            renderMapLive();
            """);

        Assert.Contains("You are at", page.NodeText("#map-live"));
        Assert.DoesNotContain("In quantum", page.NodeText("#map-live"));
    }

    [Fact]
    public void A_closed_card_stays_closed_until_it_has_something_new()
    {
        var page = Loaded();
        page.Do("renderMapLive(); mapLiveDismissed = mapLiveShownKey; renderMapLive();");
        Assert.True(page.Truth("$('#map-live').hidden"));

        page.Do("""
            jumpTo('TRAVELING', { 'vehicle.state.quantum_travel.eta_seconds': 75, 'vehicle.state.quantum_travel.remaining_distance_m': 10e9 });
            renderMapLive();
            """);
        Assert.False(page.Truth("$('#map-live').hidden"));
        Assert.Contains("In quantum to", page.NodeText("#map-live"));
    }
}
