cmake_minimum_required(VERSION 3.18)
project(lua54 C)

if(NOT LUA_SRC)
	message(FATAL_ERROR "Defina -DLUA_SRC=<pasta com o código-fonte do Lua 5.4>")
endif()

file(GLOB LUA_SOURCES "${LUA_SRC}/*.c")
list(FILTER LUA_SOURCES EXCLUDE REGEX ".*/(lua|luac|onelua|ltests)\\.c$")

add_library(lua54 SHARED ${LUA_SOURCES})
target_include_directories(lua54 PRIVATE "${LUA_SRC}")
target_compile_definitions(lua54 PRIVATE LUA_USE_POSIX LUA_USE_DLOPEN LUA_COMPAT_5_3)
set_target_properties(lua54 PROPERTIES C_STANDARD 99 C_VISIBILITY_PRESET default POSITION_INDEPENDENT_CODE ON)
target_link_libraries(lua54 m dl)
