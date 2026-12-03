grant execute on function gineco_privado.funcion_estacion() to service_role;

create function public.gineco_sugerir_cuentas(prefijo text) returns jsonb
language plpgsql stable security invoker set search_path = '' as $$
declare
    termino text := translate(
        lower(regexp_replace(btrim(prefijo), '[[:space:]]+', ' ', 'g')),
        'áéíóúü', 'aeiouu'
    );
begin
    if gineco_privado.funcion_estacion() is distinct from 'consulta' then
        return null;
    end if;
    if prefijo is null or length(prefijo) > 80 or length(btrim(termino)) < 2 then
        return '[]'::jsonb;
    end if;
    termino := btrim(termino);

    return (
        with candidatas as (
            select
                datos->>'exequatur' as usuario,
                datos->>'nombre' as nombre,
                translate(lower(datos->>'exequatur'), 'áéíóúü', 'aeiouu') as usuario_busqueda,
                translate(
                    lower(regexp_replace(datos->>'nombre', '[[:space:]]+', ' ', 'g')),
                    'áéíóúü', 'aeiouu'
                ) as nombre_busqueda
            from gineco_privado.datos_cuentas(null) as cuenta(datos)
        ), coincidencias as (
            select usuario, nombre, starts_with(usuario_busqueda, termino) as por_usuario
            from candidatas
            where starts_with(usuario_busqueda, termino)
                or strpos(' ' || nombre_busqueda, ' ' || termino) > 0
            order by por_usuario desc, nombre, usuario
            limit 8
        )
        select coalesce(
            jsonb_agg(jsonb_build_object('usuario', usuario, 'nombre', nombre)
                order by por_usuario desc, nombre, usuario),
            '[]'::jsonb
        )
        from coincidencias
    );
end
$$;

revoke all on function public.gineco_sugerir_cuentas(text) from public, anon, authenticated;
grant execute on function public.gineco_sugerir_cuentas(text) to service_role;
